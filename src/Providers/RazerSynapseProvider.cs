using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace Arctery
{
    // ------------------------------------------------------------------ Razer Synapse

    class RazerProvider
    {
        const string Src = "Razer Synapse";
        static readonly Regex V4Line = new Regex(@"^\[(?<ts>[^\]\r\n]+)\][^\r\n]*?connectingDeviceData: (?<json>[^\r\n]+)", RegexOptions.Multiline);
        static readonly Regex V4File = new Regex(@"^systray_systrayv\d+\.log$", RegexOptions.IgnoreCase);
        static readonly Regex V3a = new Regex(@"_OnBatteryLevelChanged[\s\S]{0,800}?Name:\s*(?<name>[^\r\n]*)[\s\S]{0,800}?Handle:\s*(?<handle>\d+)[\s\S]{0,800}?level\s*(?<level>\d+)(?:\s+state\s*(?<st>\d+))?", RegexOptions.IgnoreCase);
        static readonly Regex V3b = new Regex(@"_OnBatteryLevelChanged[\s\S]{0,800}?Handle:\s*(?<handle>\d+)[\s\S]{0,800}?Name:\s*(?<name>[^\r\n]*)[\s\S]{0,800}?level\s*(?<level>\d+)(?:\s+state\s*(?<st>\d+))?", RegexOptions.IgnoreCase);

        readonly Dictionary<string, DeviceState> known = new Dictionary<string, DeviceState>();

        readonly Dictionary<string, DateTime> noLevelSince = new Dictionary<string, DateTime>();
        string lastSig;

        DateTime procChecked = DateTime.MinValue;
        bool procRunning;

        FileSystemWatcher watcher;
        DateTime lastPollAt = DateTime.MinValue;

        public static string Diagnose()
        {
            var sb = new StringBuilder();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string dir = Path.Combine(local, @"Razer\RazerAppEngine\User Data\Logs");
            sb.AppendLine("Razer diag " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  dir=" + dir);
            if (!Directory.Exists(dir)) { sb.AppendLine("no folder"); return sb.ToString(); }
            var rx = new Regex("charg|battery|powerStatus|\\blevel\\b|connect|wireless|dongle|sleep|offline|online|remove|attach|detach|unplug|standby|power ?off|turned", RegexOptions.IgnoreCase);
            var files = new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories).OrderByDescending(f => f.LastWriteTime).ToList();
            foreach (var f in files.Take(60))
                sb.AppendLine(string.Format("  {0,-60} {1,10} {2:yyyy-MM-dd HH:mm:ss}", f.FullName.Substring(dir.Length), f.Length, f.LastWriteTime));
            foreach (var f in files.Where(f => (DateTime.Now - f.LastWriteTime).TotalHours < 24 && f.Length > 0).Take(25))
            {
                string text;
                try { text = ReadShared(f.FullName, 3 * 1024 * 1024); } catch (Exception ex) { sb.AppendLine("!! " + f.Name + ": " + ex.Message); continue; }
                var all = text.Split('\n').Where(l => rx.IsMatch(l)).ToList();
                // the periodic device list (every ~20 s) would push everything else out: keep only its last 3 copies
                var periodic = all.Where(l => l.Contains("connectingDeviceData")).ToList();
                var keep = new HashSet<string>(periodic.Skip(Math.Max(0, periodic.Count - 3)));
                var hits = all.Where(l => !l.Contains("connectingDeviceData") || keep.Contains(l)).ToList();
                sb.AppendLine();
                sb.AppendLine("===== " + f.FullName.Substring(dir.Length) + "  matches: " + hits.Count);
                foreach (var l in hits.Skip(Math.Max(0, hits.Count - 150)))
                {
                    string line = l.TrimEnd('\r');
                    if (line.Length > 700)
                    {
                        // for long JSON keep the beginning and the parts around powerStatus
                        int k = line.IndexOf("powerStatus", StringComparison.OrdinalIgnoreCase);
                        string around = "";
                        while (k >= 0 && around.Length < 900)
                        {
                            around += " …" + line.Substring(Math.Max(0, k - 120), Math.Min(260, line.Length - Math.Max(0, k - 120)));
                            k = line.IndexOf("powerStatus", k + 11, StringComparison.OrdinalIgnoreCase);
                        }
                        line = line.Substring(0, 220) + around;
                    }
                    sb.AppendLine(line);
                }
            }
            return sb.ToString();
        }

        public void Start() { Poller.Add("Razer", Poll); }

        // Synapse appended to a log — read it now instead of waiting for the next poll.
        void EnsureWatcher(string dir)
        {
            if (watcher != null || !Directory.Exists(dir)) return;
            try
            {
                var w = new FileSystemWatcher(dir, "*.log");
                w.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName;
                FileSystemEventHandler h = (s, e) =>
                {
                    // only the logs we read — lighting, proxy and other chatty logs are ignored
                    if (e.Name == null || !(V4File.IsMatch(e.Name) || FastFile.IsMatch(e.Name))) return;
                    if (!procRunning) procChecked = DateTime.MinValue; // Synapse has just started
                    // at most once every 1.5 seconds, even if Synapse writes to its logs non-stop
                    int since = (int)(DateTime.UtcNow - lastPollAt).TotalMilliseconds;
                    Poller.RunSoon("Razer", Math.Max(300, 1500 - since));
                };
                w.Changed += h;
                w.Created += h;
                w.EnableRaisingEvents = true;
                watcher = w;
            }
            catch (Exception ex) { Log.Write("Razer watcher: " + ex.Message); }
        }

        // Reads a file without disturbing Synapse writing to it. tailBytes > 0 — only the last N bytes.
        static string ReadShared(string path, long tailBytes)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (tailBytes > 0 && fs.Length > tailBytes) fs.Seek(-tailBytes, SeekOrigin.End);
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
        }

        static Match LastMatch(Regex rx, string text)
        {
            Match last = null;
            foreach (Match m in rx.Matches(text)) last = m;
            return last;
        }

        static bool SynapseRunning()
        {
            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    string n;
                    try { n = p.ProcessName; } catch { continue; }
                    if (n.StartsWith("Razer", StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch { return true; }
            return false;
        }

        int Poll()
        {
            if (!TrayApp.Settings.UseRazer) { procChecked = DateTime.MinValue; return 5000; }
            lastPollAt = DateTime.UtcNow;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string v4dir = Path.Combine(local, @"Razer\RazerAppEngine\User Data\Logs");
            EnsureWatcher(v4dir);
            // Listing processes is relatively expensive — check once a minute.
            if ((DateTime.UtcNow - procChecked).TotalSeconds >= 60)
            {
                procChecked = DateTime.UtcNow;
                procRunning = SynapseRunning();
            }
            if (!procRunning)
            {
                MarkAll(new HashSet<string>());
                lastSig = null;
                return 60000;
            }
            if (!PollV4(v4dir))
                PollV3(Path.Combine(local, @"Razer\Synapse3\Log\Razer Synapse 3.log"));
            // Windows does not always report appends to a log Synapse keeps open — so look every 10 s as well
            // (a few file tails, cheap)
            return 10000;
        }

        void MarkAll(HashSet<string> except)
        {
            foreach (var kv in known)
            {
                if (except.Contains(kv.Key)) continue;
                kv.Value.Connected = false;
                Store.Set(kv.Value);
            }
        }

        // ---- Synapse 4 ----
        // connectingDeviceData (systray) arrives every ~20 s and may carry a stale status.
        // Synapse writes instant changes to other logs:
        // background-manager*.log — "connectedDevices changed" with powerStatus;
        // products_<pid>_*.log    — device events BATTERY_STATUS / CHARGING_STATUS.
        // All logs are read incrementally — only new lines since the last read.
        // Not products_<pid>_ui*.log: the Synapse window dumps its whole React state there ("eq dom", "state after
        // reset", 2 MB a line), with a cached copy of the device that can be hours old. Its "level":100 showed up
        // as a 100 % spike for ten minutes on a headset that was at 95 %.
        static readonly Regex FastFile = new Regex(@"^(background-manager\d*|products_(?<pid>\d+)_(?!ui\b).*)\.log$", RegexOptions.IgnoreCase);
        static readonly Regex TsRx = new Regex(@"^\[(?<ts>\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2}\.\d{3})\]");
        static readonly Regex SerialRx = new Regex(@"\\*""serialNumber\\*""\s*:\s*\\*""(?<sn>[A-Za-z0-9_\-]+)");
        static readonly Regex CsRx = new Regex(@"\\*""chargingStatus\\*""\s*:\s*\\*""(?<v>[A-Za-z_]+)");
        static readonly Regex LvlRx = new Regex(@"\\*""level\\*""\s*:\s*(?<v>\d+)");
        static readonly Regex EvBattery = new Regex(@"""recordIdDesc""\s*:\s*""BATTERY_STATUS""\s*,\s*""data""\s*:\s*\{\s*""level""\s*:\s*(?<v>\d+)");
        static readonly Regex EvCharge = new Regex(@"""recordIdDesc""\s*:\s*""CHARGING_STATUS""[^}]*?""eventIdDesc""\s*:\s*""(?<v>\w+)""");
        static readonly Regex EvLink = new Regex(@"""recordIdDesc""\s*:\s*""WIRELESS_CONNECTION_STATUS""[^}]*?""eventIdDesc""\s*:\s*""(?<v>\w+)""");
        static readonly Regex EvStatus = new Regex(@"BATTERY STATUS\s*\{""chargingStatus""\s*:\s*""(?<cs>\w+)""\s*,\s*""level""\s*:\s*(?<lvl>\d+)");

        class FastEvent { public DateTime Ts; public string Serial; public int Pid; public int? Level; public bool? Charging; public bool? Link; }

        readonly Dictionary<string, long> filePos = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, string> pidKey = new Dictionary<int, string>();
        readonly Dictionary<string, DateTime> lastFast = new Dictionary<string, DateTime>();
        readonly Dictionary<string, DateTime> lastTray = new Dictionary<string, DateTime>();
        // The headset was switched off (WIRELESS_CONNECTION_STATUS: Disconnected) and has not come back since.
        // Synapse keeps listing it in connectingDeviceData with its last level, so only this event tells the truth.
        readonly Dictionary<string, DateTime> linkOff = new Dictionary<string, DateTime>();
        bool v4Ready;
        string lastSummary;

        static bool? ChargingFrom(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            string l = v.ToLowerInvariant();
            if (l.Contains("notcharg") || l.Contains("nocharge") || l.Contains("discharg") || l.Contains("complete") || l == "off") return false;
            if (l.Contains("charg")) return true;
            return null;
        }

        static DateTime ParseTs(string s)
        {
            DateTime t;
            return DateTime.TryParseExact(s, "yyyy/MM/dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture,
                                          System.Globalization.DateTimeStyles.AssumeLocal, out t) ? t : DateTime.MinValue;
        }

        // New complete lines since the last read; for a large file seen for the first time, only its tail.
        // The size comes from the open file, not from the folder
        // listing: while Synapse keeps a log open, Windows updates the listing's size and time only now and then
        // (hours later), so the listing would say "nothing new" while the headset has long been back on.
        string ReadNew(FileInfo f, long firstTail)
        {
            using (var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = fs.Length, pos;
                if (!filePos.TryGetValue(f.FullName, out pos)) pos = len > firstTail ? len - firstTail : 0;
                if (pos > len) pos = 0; // the file was started over
                int count = (int)Math.Min(len - pos, 8L * 1024 * 1024);
                if (count <= 0) { filePos[f.FullName] = pos; return ""; }
                fs.Seek(pos, SeekOrigin.Begin);
                var buf = new byte[count];
                int read = 0;
                while (read < count)
                {
                    int n = fs.Read(buf, read, count - read);
                    if (n <= 0) break;
                    read += n;
                }
                int last = Array.LastIndexOf(buf, (byte)'\n', read - 1);
                if (last < 0) { filePos[f.FullName] = pos; return ""; } // the line is still being written
                filePos[f.FullName] = pos + last + 1;
                return Encoding.UTF8.GetString(buf, 0, last + 1);
            }
        }

        bool PollV4(string dir)
        {
            if (!Directory.Exists(dir)) return false;
            FileInfo[] all;
            try { all = new DirectoryInfo(dir).GetFiles("*.log"); } catch { return false; }
            var tray = all.Where(f => V4File.IsMatch(f.Name)).OrderBy(f => f.LastWriteTimeUtc).ToList();
            if (tray.Count == 0) return false;
            var recent = DateTime.UtcNow.AddHours(-6);

            if (!v4Ready)
            {
                // first run: the last connectingDeviceData — create the devices
                foreach (var f in tray.AsEnumerable().Reverse())
                {
                    Match last = null;
                    try
                    {
                        last = LastMatch(V4Line, ReadShared(f.FullName, 512 * 1024));
                        if (last == null && f.Length > 512 * 1024) last = LastMatch(V4Line, ReadShared(f.FullName, 0));
                    }
                    catch { continue; }
                    if (last == null) continue;
                    string json = last.Groups["json"].Value.Trim();
                    var root = J.Parse(json);
                    // Before the devices appear: which of them were switched off before Arctery started?
                    // Otherwise a switched-off headset would flash on the taskbar with its last level for a moment.
                    foreach (var x in J.Arr(root) ?? new object[] { root })
                    {
                        int? pid0 = J.Int(J.Get(x, "productId"));
                        string sn = Sn(J.Str(x, "serialNumber"));
                        if (pid0 != null && sn != null) pidKey[pid0.Value] = "razer:" + sn;
                    }
                    InitLinks(all);
                    ParseV4(root, ParseTs(last.Groups["ts"].Value));
                    break;
                }
                // start positions from the open files: the listing's size lags behind while Synapse writes,
                // and the first poll would then replay an old snapshot from the gap
                foreach (var f in tray) { try { ReadNew(f, 0); } catch { } }
                v4Ready = true;
            }
            else
            {
                foreach (var f in tray.Where(f => f.LastWriteTimeUtc > recent || filePos.ContainsKey(f.FullName)))
                {
                    string chunk;
                    try { chunk = ReadNew(f, long.MaxValue); } catch { continue; } // new log file — from the beginning
                    if (chunk.Length == 0) continue;
                    var last = LastMatch(V4Line, chunk);
                    if (last != null) ParseV4(J.Parse(last.Groups["json"].Value.Trim()), ParseTs(last.Groups["ts"].Value));
                }
            }

            // fast logs
            var events = new List<FastEvent>();
            foreach (var f in all.Where(f => f.LastWriteTimeUtc > recent || filePos.ContainsKey(f.FullName)))
            {
                var fm = FastFile.Match(f.Name);
                if (!fm.Success) continue;
                int pid = 0;
                if (fm.Groups["pid"].Success) int.TryParse(fm.Groups["pid"].Value, out pid);
                string chunk;
                try { chunk = ReadNew(f, 256 * 1024); } catch { continue; }
                if (chunk.Length > 0) ScanFast(chunk, pid, events);
            }
            ApplyFast(events);
            // only once a device is known: the backfill keeps events of known devices only, yet marks every file
            // as imported, so starting it while Synapse still lists nothing would lose that history for good
            if (!backfillStarted && known.Count > 0) StartBackfill(dir);
            return true;
        }

        // On start: was the headset switched off before Arctery started? Find the last connection event of every
        // device in its products_<pid>_*.log (newest file first; an older one only if the newest has none).
        void InitLinks(FileInfo[] all)
        {
            var byPid = new Dictionary<int, List<FileInfo>>();
            foreach (var f in all)
            {
                var fm = FastFile.Match(f.Name);
                int pid;
                if (!fm.Success || !fm.Groups["pid"].Success || !int.TryParse(fm.Groups["pid"].Value, out pid)) continue;
                if ((DateTime.UtcNow - f.LastWriteTimeUtc).TotalDays > 7) continue; // (the listing's size may lag behind)
                List<FileInfo> l;
                if (!byPid.TryGetValue(pid, out l)) byPid[pid] = l = new List<FileInfo>();
                l.Add(f);
            }
            var events = new List<FastEvent>();
            foreach (var kv in byPid)
            {
                if (!pidKey.ContainsKey(kv.Key)) continue;
                foreach (var f in kv.Value.OrderByDescending(x => x.LastWriteTimeUtc).Take(3))
                {
                    string text;
                    try { text = ReadShared(f.FullName, 8L * 1024 * 1024); } catch { continue; }
                    if (text.IndexOf("WIRELESS_CONNECTION_STATUS", StringComparison.Ordinal) < 0) continue;
                    var list = new List<FastEvent>();
                    ScanFast(text, kv.Key, list);
                    events.AddRange(list.Where(e => e.Serial == null && (e.Link != null || e.Level != null)).Select(e => new FastEvent { Ts = e.Ts, Pid = e.Pid, Level = e.Level, Link = e.Link }));
                    break;
                }
            }
            if (events.Count == 0) return;
            // only the connection state is taken from here; levels stay as the snapshot says
            foreach (var g in events.GroupBy(e => e.Pid))
            {
                string key;
                if (!pidKey.TryGetValue(g.Key, out key)) continue;
                var lastLink = g.Where(e => e.Link != null).OrderBy(e => e.Ts).LastOrDefault();
                if (lastLink == null || lastLink.Link == true) continue;
                if (g.Any(e => e.Level != null && e.Ts > lastLink.Ts)) continue; // it has spoken since
                linkOff[key] = lastLink.Ts;
                Log.Write("Razer: product " + g.Key + " switched off since " + lastLink.Ts.ToString("yyyy-MM-dd HH:mm"));
                DeviceState d;
                if (known.TryGetValue(key, out d) && d.Connected) { d.Connected = false; Store.Set(d); }
            }
        }

        // ---- history after the fact
        // Synapse logs every change of level and charging. On start we parse what accumulated
        // while Arctery was not running (only new bytes since last time) and complete the chart.

        bool backfillStarted;

        void StartBackfill(string dir)
        {
            if (backfillStarted) return;
            backfillStarted = true;
            var pids = new Dictionary<int, string>(pidKey);
            var keys = new HashSet<string>(known.Keys);
            var t = new Thread(() =>
            {
                try { Backfill(dir, pids, keys); }
                catch (Exception ex) { Log.Write("Razer backfill: " + ex.Message); }
            }, 256 * 1024);
            t.IsBackground = true;
            t.Priority = ThreadPriority.Lowest;
            t.Name = "Razer backfill";
            t.Start();
        }

        static void Backfill(string dir, Dictionary<int, string> pids, HashSet<string> keys)
        {
            var since = DateTime.UtcNow.AddDays(-10);
            var files = new DirectoryInfo(dir).GetFiles("*.log")
                .Where(f => FastFile.IsMatch(f.Name) && f.LastWriteTimeUtc > since && f.Length > 0)
                .OrderBy(f => f.LastWriteTimeUtc).ToList();
            var events = new List<FastEvent>();
            long bytes = 0;
            foreach (var f in files)
            {
                var fm = FastFile.Match(f.Name);
                int pid = 0;
                if (fm.Groups["pid"].Success) int.TryParse(fm.Groups["pid"].Value, out pid);
                long from = History.ImportedOffset(f.Name);
                if (from < 0 || from > f.Length) from = 0;
                // Synapse reuses the numbered names of rotated logs: the offset only belongs to the file that starts
                // with the same first line. No stored mark (older history) keeps the offset as it is.
                long mark = FirstLineMark(f.FullName), stored = History.ImportedOffset(f.Name + "#t");
                if (mark > 0 && stored > 0 && stored != mark) from = 0;
                if (from >= f.Length)
                {
                    if (mark > 0 && stored != mark) History.SetImported(f.Name + "#t", mark);
                    continue;
                }
                using (var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    fs.Seek(from, SeekOrigin.Begin);
                    var buf = new byte[1 << 20];
                    var carry = new List<byte>();
                    long pos = from;
                    int n;
                    while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                    {
                        // complete lines: a tail without a line break moves to the next chunk
                        int last = Array.LastIndexOf(buf, (byte)'\n', n - 1);
                        if (last < 0) { carry.AddRange(buf.Take(n)); pos += n; continue; }
                        carry.AddRange(buf.Take(last + 1));
                        ScanFast(Encoding.UTF8.GetString(carry.ToArray()), pid, events);
                        carry.Clear();
                        carry.AddRange(buf.Skip(last + 1).Take(n - last - 1));
                        pos += n;
                    }
                    bytes += pos - from;
                    History.SetImported(f.Name, pos - carry.Count);
                    if (mark > 0) History.SetImported(f.Name + "#t", mark);
                }
            }
            if (events.Count == 0) return;

            // events → full states (level + charging) per device
            int added = 0;
            foreach (var grp in events.GroupBy(e => e.Serial != null ? "razer:" + e.Serial : (pids.ContainsKey(e.Pid) ? pids[e.Pid] : null)))
            {
                if (grp.Key == null || !keys.Contains(grp.Key)) continue;
                var list = grp.OrderBy(e => e.Ts).ToList();
                var states = new List<HistSample>();
                int? level = null;
                bool charging = false;
                for (int i = 0; i < list.Count; i++)
                {
                    var e = list[i];
                    if (e.Level != null) level = e.Level;
                    if (e.Charging != null) charging = e.Charging.Value;
                    if (level == null) continue;
                    // a burst of events within a couple of seconds (Synapse "flickers" the status when a cable is plugged in) — take the last one
                    if (i + 1 < list.Count && (list[i + 1].Ts - e.Ts).TotalSeconds < 5) continue;
                    var st = new HistSample();
                    st.T = (long)(e.Ts.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                    st.P = Math.Max(0, Math.Min(100, level.Value));
                    st.C = charging;
                    states.Add(st);
                }
                History.Backfill(grp.Key, states);
                added += states.Count;
            }
            History.Save(true);
            Log.Write("Razer backfill: " + (bytes / 1024) + " KB of Synapse logs, " + added + " states");
        }

        // The time of a log's first line, in milliseconds since 1970, or 0 when it cannot be read.
        static long FirstLineMark(string path)
        {
            try
            {
                var buf = new byte[64];
                int n;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    n = fs.Read(buf, 0, buf.Length);
                var m = TsRx.Match(Encoding.UTF8.GetString(buf, 0, n).TrimStart('\uFEFF'));
                if (!m.Success) return 0;
                var ts = ParseTs(m.Groups["ts"].Value);
                if (ts == DateTime.MinValue) return 0;
                return (long)(ts - new DateTime(1970, 1, 1)).TotalMilliseconds;
            }
            catch { return 0; }
        }

        static void ScanFast(string chunk, int pid, List<FastEvent> outList)
        {
            foreach (string raw in chunk.Split('\n'))
            {
                bool ps = raw.IndexOf("powerStatus", StringComparison.Ordinal) >= 0;
                bool ev = pid > 0 && (raw.IndexOf("BATTERY_STATUS", StringComparison.Ordinal) >= 0 || raw.IndexOf("CHARGING_STATUS", StringComparison.Ordinal) >= 0 ||
                                      raw.IndexOf("BATTERY STATUS", StringComparison.Ordinal) >= 0 ||
                                      raw.IndexOf("WIRELESS_CONNECTION_STATUS", StringComparison.Ordinal) >= 0);
                if (!ps && !ev) continue;
                var tm = TsRx.Match(raw);
                if (!tm.Success) continue;
                var ts = ParseTs(tm.Groups["ts"].Value);
                if (ts == DateTime.MinValue) continue;

                if (ps)
                {
                    // "connectedDevices changed" contains both the new and the old value — take only the new one
                    string line = raw;
                    int nv = line.IndexOf("newValue", StringComparison.Ordinal), ov = line.IndexOf("oldValue", StringComparison.Ordinal);
                    if (nv >= 0 && ov > nv) line = line.Substring(0, ov);
                    else if (ov >= 0 && nv > ov) line = line.Substring(nv);
                    var sns = SerialRx.Matches(line);
                    for (int i = 0; i < sns.Count; i++)
                    {
                        int from = sns[i].Index;
                        int to = i + 1 < sns.Count ? sns[i + 1].Index : line.Length;
                        int k = line.IndexOf("powerStatus", from, to - from, StringComparison.Ordinal);
                        if (k < 0) continue;
                        string win = line.Substring(k, Math.Min(260, to - k));
                        var e = new FastEvent { Ts = ts, Serial = Sn(sns[i].Groups["sn"].Value), Pid = 0 };
                        var cm = CsRx.Match(win);
                        var lm = LvlRx.Match(win);
                        bool off = cm.Success && cm.Groups["v"].Value.Equals("off", StringComparison.OrdinalIgnoreCase);
                        if (cm.Success)
                        {
                            e.Charging = ChargingFrom(cm.Groups["v"].Value);
                            e.Link = !off; // "off" = switched off
                        }
                        int lv;
                        // a switched-off headset is listed with "level":100, a placeholder
                        if (!off && lm.Success && int.TryParse(lm.Groups["v"].Value, out lv)) e.Level = lv;
                        if (e.Level != null || e.Charging != null || e.Link != null) outList.Add(e);
                    }
                }
                if (ev)
                {
                    var e = new FastEvent { Ts = ts, Pid = pid };
                    int lv;
                    var bm = EvBattery.Match(raw);
                    if (bm.Success && int.TryParse(bm.Groups["v"].Value, out lv)) e.Level = lv;
                    var cm = EvCharge.Match(raw);
                    if (cm.Success) e.Charging = ChargingFrom(cm.Groups["v"].Value);
                    var sm = EvStatus.Match(raw);
                    if (sm.Success)
                    {
                        bool off = sm.Groups["cs"].Value.Equals("off", StringComparison.OrdinalIgnoreCase);
                        if (!off && int.TryParse(sm.Groups["lvl"].Value, out lv)) e.Level = lv; // "off": level 100 is a placeholder
                        e.Charging = ChargingFrom(sm.Groups["cs"].Value);
                        if (off) e.Link = false;
                    }
                    var km = EvLink.Match(raw);
                    if (km.Success)
                    {
                        string v = km.Groups["v"].Value.ToLowerInvariant();
                        if (v.Contains("disconnect")) e.Link = false;
                        else if (v.Contains("connect")) e.Link = true;
                    }
                    if (e.Level != null || e.Charging != null || e.Link != null) outList.Add(e);
                }
            }
        }

        void ApplyFast(List<FastEvent> events)
        {
            if (events.Count == 0) return;
            var changed = new HashSet<DeviceState>();
            foreach (var e in events.OrderBy(x => x.Ts))
            {
                string key = null;
                if (e.Serial != null) key = "razer:" + e.Serial;
                else if (e.Pid > 0) pidKey.TryGetValue(e.Pid, out key);
                DeviceState d;
                if (key == null || !known.TryGetValue(key, out d)) continue;

                // switched off / on: applies however old the record is — the snapshots carry no connection state
                DateTime offAt;
                bool isOff = linkOff.TryGetValue(key, out offAt);
                if (e.Link == false && (!isOff || e.Ts > offAt))
                {
                    linkOff[key] = e.Ts;
                    if (d.Connected) { d.Connected = false; changed.Add(d); }
                }
                else if (isOff && e.Ts > offAt && (e.Link == true || (e.Level != null && e.Serial == null && e.Link == null)))
                {
                    // back on: "Connected", a saved snapshot with a status other than "off", or a battery report
                    // from the headset itself
                    linkOff.Remove(key);
                    if (!d.Connected) { d.Connected = true; changed.Add(d); }
                }
                if (e.Level == null && e.Charging == null) continue;

                DateTime prev, tray;
                if (lastFast.TryGetValue(key, out prev) && e.Ts < prev) continue;
                // old records (from the log tail on start) do not override a fresh snapshot
                if (lastTray.TryGetValue(key, out tray) && e.Ts < tray.AddMinutes(-2)) continue;
                lastFast[key] = e.Ts;
                if (e.Level != null && e.Level.Value >= 0 && e.Level.Value <= 100 && d.Percent != e.Level.Value) { d.Percent = e.Level.Value; changed.Add(d); }
                if (e.Charging != null && d.Charging != e.Charging.Value) { d.Charging = e.Charging.Value; changed.Add(d); }
            }
            foreach (var d in changed)
            {
                Log.Write("Razer (instant): " + d.Name + " " + (d.Connected ? d.Percent + "%" + (d.Charging ? " charging" : "") : "switched off"));
                Store.Set(d);
            }
        }

        static string NameOf(object x)
        {
            string name = null;
            var nameObj = J.Get(x, "name");
            if (nameObj is string) name = (string)nameObj;
            else if (nameObj is Dictionary<string, object>)
            {
                name = J.Str(nameObj, "en") ?? J.Str(nameObj, "en_US");
                if (name == null)
                    foreach (var v in ((Dictionary<string, object>)nameObj).Values)
                        if (v is string) { name = (string)v; break; }
            }
            return string.IsNullOrEmpty(name) ? "Razer" : name;
        }

        // a serial number, or null for none and for placeholders such as "NOSERIALNUMBER" or "000000"
        public static string Sn(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            string u = s.Trim().ToUpperInvariant();
            if (u.Length == 0 || u.Contains("NOSERIAL") || u == "N/A" || u == "NA" || u == "UNKNOWN" || u == "DEFAULT" || u.Trim('0').Length == 0) return null;
            return s.Trim();
        }

        void ParseV4(object json, DateTime ts)
        {
            if (json == null) return;
            var list = J.Arr(json) ?? new object[] { json };
            var seen = new HashSet<string>();
            var parsed = new List<DeviceState>();
            foreach (var x in list)
            {
                var ps = J.Get(x, "powerStatus");
                int? level = ps is Dictionary<string, object>
                    ? (J.Int(J.Get(ps, "level")) ?? J.Int(J.Get(ps, "batteryLevel")) ?? J.Int(J.Get(ps, "percent")) ?? J.Int(J.Get(ps, "percentage")))
                    : null;
                if (level == null)
                {
                    // At the moment a cable is plugged in Synapse lists the device without a level for a few seconds —
                    // it is still connected. A device that is switched off is also listed without a level, but for good:
                    // after 90 seconds without a level it counts as disconnected.
                    string sn0 = Sn(J.Str(x, "serialNumber"));
                    string k0 = string.IsNullOrEmpty(sn0) ? null : "razer:" + sn0;
                    if (k0 != null && known.ContainsKey(k0))
                    {
                        DateTime since;
                        if (!noLevelSince.TryGetValue(k0, out since)) noLevelSince[k0] = since = DateTime.UtcNow;
                        if ((DateTime.UtcNow - since).TotalSeconds < 90) seen.Add(k0);
                    }
                    continue;
                }

                string name = NameOf(x);

                string serial = Sn(J.Str(x, "serialNumber"));
                // Synapse 4 can list one headset twice: by its serial and once more (through the receiver) with the
                // placeholder "NOSERIALNUMBER". The second entry is the same device and is skipped.
                if (serial == null && list.Any(o => o != x && Sn(J.Str(o, "serialNumber")) != null && NameOf(o) == name)) continue;
                string key = "razer:" + (string.IsNullOrEmpty(serial) ? name : serial);
                noLevelSince.Remove(key);
                DeviceState d;
                if (!known.TryGetValue(key, out d))
                {
                    d = new DeviceState();
                    d.Key = key;
                    known[key] = d;
                }
                d.Name = name;
                d.Source = Src;
                string typeHint = (J.Str(x, "category") ?? "") + " " + (J.Str(x, "type") ?? "") + " " + (J.Str(x, "deviceType") ?? "") + " " + (J.Str(x, "productType") ?? "");
                d.Kind = KindGuess.FromText(name);
                if (d.Kind == DevKind.Other) d.Kind = KindGuess.FromType(typeHint, name);
                if (ts != DateTime.MinValue) lastTray[key] = ts;
                int? pid = J.Int(J.Get(x, "productId"));
                if (pid != null) pidKey[pid.Value] = key;
                // if there was a recent instant event from the other logs — this snapshot may be stale
                DateTime fastAt;
                bool fresh = lastFast.TryGetValue(key, out fastAt) && ts != DateTime.MinValue && (ts - fastAt).TotalMinutes < 10;
                // Synapse's own status: "Charging", "NoCharge_BatteryFull" (= on battery, despite the name) and "off" —
                // the headset is switched off or out of range; the level stays the last known one.
                string status = (J.Str(ps, "chargingStatus") ?? "").Trim().ToLowerInvariant();
                DateTime offSince;
                if (status == "off") { if (!linkOff.ContainsKey(key)) linkOff[key] = ts != DateTime.MinValue ? ts : DateTime.Now; }
                else if (status.Length > 0 && linkOff.TryGetValue(key, out offSince) && (ts == DateTime.MinValue || ts > offSince)) linkOff.Remove(key);
                if (!fresh || d.Percent < 0)
                {
                    d.Percent = Math.Max(0, Math.Min(100, level.Value));
                    d.Charging = status == "charging" || status == "charge";
                }
                d.Connected = !linkOff.ContainsKey(key);
                parsed.Add(d);
                if (d.Connected) seen.Add(key);
            }
            // Synapse sometimes reports "charging" for every device at once — then keep one, the one with the highest
            // level. Two devices really charging side by side (not all of them) are left alone.
            if (parsed.Count > 1 && parsed.All(p => p.Charging))
            {
                var charging = parsed.Where(p => !lastFast.ContainsKey(p.Key)).OrderByDescending(p => p.Percent).ToList();
                for (int i = 1; i < charging.Count; i++) charging[i].Charging = false;
            }
            foreach (var d in parsed) Store.Set(d);
            MarkAll(seen);
            // a short line in the log when something changes — no raw data with serial numbers
            string sum = string.Join(", ", parsed.Select(d => d.Name + " " + d.Percent + "%" + (d.Connected ? (d.Charging ? " charging" : "") : " off")).ToArray());
            if (sum.Length == 0) sum = "no devices with a battery";
            if (sum != lastSummary) { lastSummary = sum; Log.Write("Razer devices: " + sum); }
        }

        void PollV3(string path)
        {
            if (!File.Exists(path)) return;
            var fi = new FileInfo(path);
            string sig = fi.Length + ":" + fi.LastWriteTimeUtc.Ticks;
            if (sig == lastSig) return;
            lastSig = sig;
            string text = ReadShared(path, 4 * 1024 * 1024);
            var rows = new SortedDictionary<int, Match>();
            foreach (Match m in V3a.Matches(text)) rows[m.Index] = m;
            foreach (Match m in V3b.Matches(text)) if (!rows.ContainsKey(m.Index)) rows[m.Index] = m;
            var byHandle = new Dictionary<string, Match>();
            foreach (var kv in rows) byHandle[kv.Value.Groups["handle"].Value] = kv.Value;
            var seen = new HashSet<string>();
            foreach (var kv in byHandle)
            {
                var m = kv.Value;
                string name = m.Groups["name"].Value.Trim();
                if (name.Length == 0) name = "Razer";
                string key = "razer3:" + kv.Key;
                DeviceState d;
                if (!known.TryGetValue(key, out d))
                {
                    d = new DeviceState();
                    d.Key = key;
                    known[key] = d;
                }
                d.Name = name;
                d.Source = Src + " 3";
                d.Kind = KindGuess.FromText(name);
                int lvl;
                int.TryParse(m.Groups["level"].Value, out lvl);
                d.Percent = Math.Max(0, Math.Min(100, lvl));
                d.Charging = m.Groups["st"].Success && m.Groups["st"].Value != "0";
                d.Connected = true;
                Store.Set(d);
                seen.Add(key);
            }
            MarkAll(seen);
        }
    }
}
