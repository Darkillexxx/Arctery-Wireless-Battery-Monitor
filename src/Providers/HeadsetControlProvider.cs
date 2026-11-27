using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Arctery
{
    // ------------------------------------------------------------------ HeadsetControl

    // HeadsetControl is a free, open program that knows the receivers of many wireless headsets (SteelSeries,
    // HyperX, Corsair, Logitech, Sony and others). Arctery does not include it: when headsetcontrol.exe is next to
    // Arctery.exe, in Arctery's settings folder or on PATH, it is run as "headsetcontrol -b -o json" once a minute
    // and its answer is read. It is a separate program under its own license (GPL); nothing of it is built in.
    class HeadsetControlProvider
    {
        public const string Src = "HeadsetControl";
        public const string Download = "https://github.com/Sapd/HeadsetControl/releases";
        public static volatile bool Installed;

        readonly HashSet<string> keys = new HashSet<string>();
        readonly Dictionary<string, int> lastLevel = new Dictionary<string, int>();
        string exe;
        DateTime lastLook = DateTime.MinValue;
        string lastError;

        public void Start()
        {
            var t = new Thread(Loop, 256 * 1024);
            t.IsBackground = true;
            t.Name = "HeadsetControl";
            t.Start();
        }

        void Loop()
        {
            Thread.Sleep(4000);
            while (true)
            {
                int wait = 60000;
                try { wait = Poll(); }
                catch (Exception ex) { Log.Write("HeadsetControl: " + ex.Message); }
                Thread.Sleep(wait);
            }
        }

        public static string Find()
        {
            var places = new List<string>();
            try { places.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "headsetcontrol.exe")); } catch { }
            try { places.Add(Path.Combine(Log.Dir, "headsetcontrol.exe")); } catch { }
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                if (dir.Trim().Length == 0) continue;
                try { places.Add(Path.Combine(dir.Trim().Trim('"'), "headsetcontrol.exe")); } catch { }
            }
            foreach (var p in places) if (File.Exists(p)) return p;
            return null;
        }

        int Poll()
        {
            var seen = new HashSet<string>();
            int wait = 60000;
            if (TrayApp.Settings.UseHeadsetControl)
            {
                if (exe == null || !File.Exists(exe) || (DateTime.UtcNow - lastLook).TotalMinutes > 5)
                {
                    exe = Find();
                    lastLook = DateTime.UtcNow;
                    Installed = exe != null;
                }
                if (exe != null)
                {
                    string json = Run(exe, "-b -o json", 8000);
                    if (json != null) Parse(json, seen);
                    foreach (var k in seen) if (Charging.Contains(k)) wait = 30000;
                }
                else wait = 60000;   // look again in a minute: it may have just been downloaded
            }
            foreach (var k in keys) if (!seen.Contains(k)) Store.SetDisconnected(k);
            return wait;
        }

        readonly HashSet<string> Charging = new HashSet<string>();

        void Parse(string json, HashSet<string> seen)
        {
            int start = json.IndexOf('{');
            if (start < 0) return;
            var root = J.Parse(json.Substring(start));
            Charging.Clear();
            foreach (var dev in J.Arr(J.Get(root, "devices")) ?? new object[0])
            {
                var bat = J.Get(dev, "battery");
                if (bat == null) continue;
                string vid = Hex(J.Get(dev, "id_vendor")), pid = Hex(J.Get(dev, "id_product"));
                // the vendor's own app already reports these
                if (vid == "046d" && Store.HasSource("Logitech")) continue;
                if (vid == "1532" && Store.HasSource("Razer")) continue;
                string status = (J.Str(bat, "status") ?? "").ToUpperInvariant();
                int level = J.Int(J.Get(bat, "level")) ?? -1;
                string key = "hsc:" + vid + pid;
                if (status == "BATTERY_UNAVAILABLE" || status.Length == 0) continue;
                bool charging = status == "BATTERY_CHARGING";
                // while charging some headsets give no level: the last one known is kept, or none is shown
                int last;
                if (level < 0 || level > 100)
                {
                    if (!charging) continue;
                    level = lastLevel.TryGetValue(key, out last) ? last : -1;
                }
                else lastLevel[key] = level;
                var d = new DeviceState();
                d.Key = key;
                d.Name = J.Str(dev, "device") ?? J.Str(dev, "product") ?? "Headset";
                d.Source = Src;
                d.Kind = DevKind.Headset;
                d.Percent = level;
                d.Charging = charging;
                d.Connected = true;
                Store.Set(d);
                seen.Add(key);
                keys.Add(key);
                if (charging) Charging.Add(key);
            }
        }

        // "0x1038" or 4152: the id as four hex digits
        static string Hex(object v)
        {
            var s = v as string;
            if (s == null) { int? n = J.Int(v); return n.HasValue ? n.Value.ToString("x4") : "0000"; }
            return s.Trim().ToLowerInvariant().Replace("0x", "").PadLeft(4, '0');
        }

        string Run(string file, string args, int timeoutMs)
        {
            var psi = new ProcessStartInfo(file, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            try
            {
                using (var p = Process.Start(psi))
                {
                    var outTask = p.StandardOutput.ReadToEndAsync();
                    p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        Note("did not answer in " + timeoutMs / 1000 + " s");
                        return null;
                    }
                    lastError = null;
                    return outTask.Result;
                }
            }
            catch (Exception ex) { Note(ex.Message); return null; }
        }

        void Note(string msg)
        {
            if (msg == lastError) return;
            lastError = msg;
            Log.Write("HeadsetControl: " + msg);
        }
    }
}
