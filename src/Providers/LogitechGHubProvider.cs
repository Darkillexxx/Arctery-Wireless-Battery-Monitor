using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Arctery
{
    // ------------------------------------------------------------------ Logitech G HUB

    class GHubProvider
    {
        const string Src = "Logitech G HUB";
        readonly Dictionary<string, string> rawToKey = new Dictionary<string, string>();
        // devices G HUB lists as switched off: it still answers battery requests for them with the last known
        // value, which must not bring them back as "connected"
        readonly HashSet<string> offline = new HashSet<string>();
        readonly Dictionary<string, DeviceState> known = new Dictionary<string, DeviceState>();
        ClientWebSocket ws;

        public void Start()
        {
            var t = new Thread(Run, 256 * 1024);
            t.IsBackground = true;
            t.Name = "GHub";
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        bool sessionOpened;
        string lastSummary;

        void Run()
        {
            int pause = 10000;
            while (true)
            {
                if (!TrayApp.Settings.UseGHub) { Thread.Sleep(3000); continue; }
                sessionOpened = false;
                try { Session(); }
                catch (Exception ex)
                {
                    var inner = ex is AggregateException && ex.InnerException != null ? ex.InnerException : ex;
                    if (!(inner is WebSocketException)) Log.Write("G HUB: " + inner.Message);
                }
                foreach (var kv in known)
                {
                    kv.Value.Connected = false;
                    offline.Add(kv.Key);
                    Store.Set(kv.Value);
                }
                // G HUB not running (or not installed): try again in 10 s, then less and less often, up to once a minute
                pause = sessionOpened ? 10000 : Math.Min(60000, pause * 2);
                Thread.Sleep(pause);
            }
        }

        void Send(string verb, string path)
        {
            var text = "{\"msgId\":\"\",\"verb\":\"" + verb + "\",\"path\":\"" + path + "\"}";
            var bytes = Encoding.UTF8.GetBytes(text);
            ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).Wait(5000);
        }

        void Session()
        {
            using (ws = new ClientWebSocket())
            {
                try { ws.Options.SetRequestHeader("Origin", "file://"); } catch { }
                ws.Options.AddSubProtocol("json");
                ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                    ws.ConnectAsync(new Uri("ws://127.0.0.1:9010"), cts.Token).Wait();
                    sessionOpened = true;
                Log.Write("G HUB: connected");

                Send("SUBSCRIBE", "/devices/state/changed");
                Send("SUBSCRIBE", "/battery/state/changed");
                Send("GET", "/devices/list");
                var lastList = DateTime.Now;

                var buf = new byte[32 * 1024];
                var ms = new MemoryStream();
                while (ws.State == WebSocketState.Open)
                {
                    Task<WebSocketReceiveResult> task = ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
                    while (!task.Wait(1000))
                    {
                        if (!TrayApp.Settings.UseGHub) { try { ws.Abort(); } catch { } return; }
                        if ((DateTime.Now - lastList).TotalSeconds > 60)
                        {
                            Send("GET", "/devices/list");
                            lastList = DateTime.Now;
                        }
                    }
                    var r = task.Result;
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    ms.Write(buf, 0, r.Count);
                    if (r.EndOfMessage)
                    {
                        var text = Encoding.UTF8.GetString(ms.ToArray());
                        ms.SetLength(0);
                        try { Handle(text); }
                        catch (Exception ex) { Log.Write("G HUB parse: " + ex.Message); }
                    }
                }
            }
        }

        void Handle(string text)
        {
            var msg = J.Parse(text);
            if (msg == null) return;
            string path = J.Str(msg, "path") ?? "";
            var payload = J.Get(msg, "payload");
            if (payload == null) return;

            if (path == "/devices/list")
            {
                ParseList(payload);
            }
            else if (path == "/devices/state/changed") ParseState(payload);
            else if (path == "/battery/state/changed" || Regex.IsMatch(path, @"^/battery/[^/]+/state$")) ParseBattery(payload);
        }

        void ParseList(object payload)
        {
            var arr = J.Arr(J.Get(payload, "deviceInfos"));
            if (arr == null) return;
            var seen = new HashSet<string>();
            var summary = new StringBuilder();
            // The key is the model, so names and history survive G HUB renumbering its ids. Two devices of the same
            // model: the first (by id) keeps the plain key, the others get their G HUB id added.
            var firstOfModel = new Dictionary<string, string>();
            foreach (var dev in arr)
            {
                string id0 = J.Str(dev, "id");
                if (string.IsNullOrEmpty(id0)) continue;
                string b0 = BaseKey(dev);
                string cur;
                if (!firstOfModel.TryGetValue(b0, out cur) || string.CompareOrdinal(id0, cur) < 0) firstOfModel[b0] = id0;
            }
            foreach (var dev in arr)
            {
                string id = J.Str(dev, "id");
                if (string.IsNullOrEmpty(id)) continue;
                bool hasBattery = J.Bool(J.Get(J.Get(dev, "capabilities"), "hasBatteryStatus"));
                if (!hasBattery) continue;
                string name = J.Str(dev, "extendedDisplayName") ?? J.Str(dev, "displayName") ?? "Logitech";
                string key = BaseKey(dev);
                if (firstOfModel[key] != id) key += "#" + id;
                rawToKey[id] = key;

                DeviceState d;
                if (!known.TryGetValue(key, out d))
                {
                    d = new DeviceState();
                    d.Key = key;
                    known[key] = d;
                }
                d.Name = name;
                d.Source = Src;
                d.Kind = KindGuess.FromType(J.Str(dev, "deviceType"), name);
                bool on = IsOn(J.Str(dev, "state"));
                if (on) offline.Remove(key); else offline.Add(key);
                d.Connected = on;
                Store.Set(d);
                seen.Add(key);
                summary.Append(summary.Length > 0 ? ", " : "").Append(name).Append(" (").Append(J.Str(dev, "state") ?? "?").Append(")");
                if (on) Send("GET", "/battery/" + id + "/state");
            }
            // the log gets a short line when the list changes — no raw data with serial numbers
            string sum = summary.Length > 0 ? summary.ToString() : "no devices with a battery";
            if (sum != lastSummary) { lastSummary = sum; Log.Write("G HUB devices: " + sum); }
            foreach (var kv in known)
            {
                if (!seen.Contains(kv.Key))
                {
                    // gone from the list: a late battery report must not bring it back
                    offline.Add(kv.Key);
                    kv.Value.Connected = false;
                    Store.Set(kv.Value);
                }
            }
        }

        static string BaseKey(object dev)
        {
            string model = J.Str(dev, "deviceModel");
            string name = J.Str(dev, "extendedDisplayName") ?? J.Str(dev, "displayName") ?? "Logitech";
            return "ghub:" + (string.IsNullOrEmpty(model) ? name : model);
        }

        void ParseState(object payload)
        {
            string id = J.Str(payload, "id");
            string st = (J.Str(payload, "state") ?? "").ToLowerInvariant();
            string key;
            if (id != null && !IsOn(st) && rawToKey.TryGetValue(id, out key))
            {
                DeviceState d;
                offline.Add(key);
                if (known.TryGetValue(key, out d))
                {
                    d.Connected = false;
                    Store.Set(d);
                }
            }
            else
            {
                Send("GET", "/devices/list");
            }
        }

        void ParseBattery(object payload)
        {
            string id = J.Str(payload, "deviceId");
            int? pct = J.Int(J.Get(payload, "percentage"));
            if (id == null || pct == null) return;
            string key;
            DeviceState d;
            if (!rawToKey.TryGetValue(id, out key) || !known.TryGetValue(key, out d))
            {
                Send("GET", "/devices/list");
                return;
            }
            d.Percent = Math.Max(0, Math.Min(100, pct.Value));
            d.Charging = J.Bool(J.Get(payload, "charging"));
            d.Connected = !offline.Contains(key);
            Store.Set(d);
        }

        // G HUB device states: ACTIVE while the device is on; NOT_CONNECTED (and the like) when it is off or out of range.
        // An empty or unknown state counts as on, as before.
        static bool IsOn(string state)
        {
            string st = (state ?? "").Trim().ToLowerInvariant();
            return !(st.Contains("not_connected") || st.Contains("disconnected") || st.Contains("inactive")
                  || st.Contains("offline") || st.Contains("absent") || st.Contains("powered_off"));
        }
    }
}
