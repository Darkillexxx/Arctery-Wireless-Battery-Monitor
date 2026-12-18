using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Arctery
{
    // ------------------------------------------------------------------ charge history and estimates

    public class HistoryFile
    {
        // a sample is packed into a long: unix_seconds * 512 + (charging ? 256 : 0) + percent
        public Dictionary<string, List<long>> S { get; set; }
        public Dictionary<string, double> Drain { get; set; }  // learned discharge rate, %/h
        public Dictionary<string, double> Charge { get; set; } // learned charge rate, %/h
        public Dictionary<string, long> Imported { get; set; } // how many bytes of vendor logs have already been parsed

        public HistoryFile()
        {
            S = new Dictionary<string, List<long>>();
            Imported = new Dictionary<string, long>();
            Drain = new Dictionary<string, double>();
            Charge = new Dictionary<string, double>();
        }
    }

    public struct HistSample
    {
        public long T;
        public int P;
        public bool C;
    }

    static class History
    {
        static HistoryFile fd = new HistoryFile();
        static readonly object gate = new object(); // history is also extended from a background thread (Razer log import)
        static bool dirty;
        static DateTime lastSave = DateTime.UtcNow;
        static DateTime lastTouch = DateTime.UtcNow;
        internal static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        const long KeepSeconds = 10 * 24 * 3600; // a week on the daily chart + margin

        static string FilePath { get { return Path.Combine(Log.Dir, "history.json"); } }

        public static long Now() { return (long)(DateTime.UtcNow - Epoch).TotalSeconds; }

        static HistSample Unpack(long v)
        {
            var s = new HistSample();
            s.T = v >> 9;
            s.P = (int)(v & 255);
            s.C = ((v >> 8) & 1) == 1;
            return s;
        }

        public static void Load()
        {
            try
            {
                {
                    var ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = int.MaxValue;
                    var f = SafeFile.Read(FilePath, t => ser.Deserialize<HistoryFile>(t), "History");
                    if (f != null)
                    {
                        if (f.S == null) f.S = new Dictionary<string, List<long>>();
                        if (f.Drain == null) f.Drain = new Dictionary<string, double>();
                        if (f.Charge == null) f.Charge = new Dictionary<string, double>();
                        if (f.Imported == null) f.Imported = new Dictionary<string, long>();
                        // the app was not running since the last save — mark that as a gap,
                        // otherwise the chart would "extend" the previous state (e.g. charging) over all that time
                        long savedAt = (long)((File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.UtcNow) - Epoch).TotalSeconds;
                        foreach (var l in f.S.Values) DropBursts(l);
                        foreach (var l in f.S.Values) if (DropSpikes(l)) dirty = true;
                        foreach (var l in f.S.Values)
                        {
                            if (l == null || l.Count == 0) continue;
                            var last = Unpack(l[l.Count - 1]);
                            if (last.P != Offline && savedAt > last.T) l.Add(savedAt * 512 + Offline);
                        }
                        fd = f;
                    }
                }
            }
            catch (Exception ex) { Log.Write("History load: " + ex.Message); }
        }

        // Older files can hold the burst Store now filters out (100%, 99%, 98%... one a second after a cable
        // was pulled). A level that changed again within 5 seconds was never real: it is dropped.
        static void DropBursts(List<long> l)
        {
            if (l == null || l.Count < 3) return;
            var keep = new List<long>(l.Count);
            for (int i = 0; i < l.Count; i++)
            {
                var a = Unpack(l[i]);
                if (i > 0 && i + 1 < l.Count && a.P != Offline)
                {
                    var b = Unpack(l[i + 1]);
                    if (b.P != Offline && b.P != a.P && b.T - a.T < 5) continue;
                }
                keep.Add(l[i]);
            }
            if (keep.Count != l.Count) { l.Clear(); l.AddRange(keep); }
        }

        // Up to 4.3.5 the Razer source also read the Synapse window's state dumps, with a stale "level":100 in them:
        // 96, 100, 95 while on battery. A level that rose without charging and fell back to where it was, or lower,
        // with the next sample was never real: it is dropped. New batteries (10, 100, 99) stay.
        static bool DropSpikes(List<long> l)
        {
            if (l == null || l.Count < 3) return false;
            bool any = false;
            for (int i = l.Count - 2; i >= 1; i--)
            {
                var a = Unpack(l[i - 1]);
                var b = Unpack(l[i]);
                var c = Unpack(l[i + 1]);
                if (a.P == Offline || b.P == Offline || c.P == Offline || a.C || b.C || c.C) continue;
                if (b.P > a.P && c.P <= a.P) { l.RemoveAt(i); any = true; }
            }
            return any;
        }

        public static void Save(bool force)
        {
            lock (gate)
            {
                if (!force && asleepTicks >= 0 && ++asleepTicks >= 60) asleepTicks = -1; // see Asleep()
                if (!dirty)
                {
                    // Load takes the file time as the moment the app stopped. With nothing new to save it would be
                    // the last level change, hours ago, after a sign-out or a kill: keep the time close to now.
                    if ((force || (DateTime.UtcNow - lastTouch).TotalMinutes >= 5) && File.Exists(FilePath))
                    {
                        try { File.SetLastWriteTimeUtc(FilePath, DateTime.UtcNow); } catch { }
                        lastTouch = DateTime.UtcNow;
                    }
                    return;
                }
                if (!force && (DateTime.UtcNow - lastSave).TotalMinutes < 2) return; // the file is tiny — save often so history is not lost
                try
                {
                    var ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = int.MaxValue;
                    SafeFile.Write(FilePath, ser.Serialize(fd));
                    dirty = false;
                    lastSave = lastTouch = DateTime.UtcNow;
                }
                catch (Exception ex) { Log.Write("History save: " + ex.Message); }
            }
        }

        // the whole history as it is now, for a backup
        public static string Export()
        {
            lock (gate)
            {
                var ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;
                return ser.Serialize(fd);
            }
        }

        // "Device disconnected" marker — percent 127 (real values are 0…100).
        public const int Offline = 127;

        // Between "the PC goes to sleep" and "it woke up" connected samples are not recorded: a Sync in the last
        // second before the freeze would count the whole night as time in use. Ticks stop while the PC sleeps, so a
        // minute of ticks means it did not really sleep (no Resume came), and recording goes on.
        static int asleepTicks = -1;

        public static void Asleep() { lock (gate) asleepTicks = 0; }
        public static void Woke() { lock (gate) asleepTicks = -1; }
        // true while connected samples are not recorded, see Asleep()
        public static bool Paused { get { lock (gate) return asleepTicks >= 0; } }

        // The app stops: every device ends with a gap now, not at the time of the last save.
        public static void MarkStopped()
        {
            lock (gate)
            {
                if (EndAt(fd, Now())) dirty = true;
            }
        }

        // Adds a "disconnected" marker at time t to every list that does not end with one (and ends before t).
        public static bool EndAt(HistoryFile h, long t)
        {
            if (h == null || h.S == null) return false;
            bool any = false;
            foreach (var l in h.S.Values)
            {
                if (l == null || l.Count == 0) continue;
                var last = Unpack(l[l.Count - 1]);
                if (last.P == Offline || last.T > t) continue;
                l.Add(t * 512 + Offline);
                any = true;
            }
            return any;
        }

        // Only changes of level, charging mode and connection are recorded — a few dozen samples a day.
        public static void Record(DeviceState d)
        {
            lock (gate)
            {
                List<long> l;
                fd.S.TryGetValue(d.Key, out l);
                if (!d.Connected)
                {
                    // disconnected — add a marker so the chart shows a gap instead of a "frozen" level
                    if (l != null && l.Count > 0 && Unpack(l[l.Count - 1]).P != Offline)
                    {
                        l.Add(Now() * 512 + Offline);
                        dirty = true;
                    }
                    return;
                }
                if (d.Percent < 0 || asleepTicks >= 0) return;
                if (l == null)
                {
                    l = new List<long>();
                    fd.S[d.Key] = l;
                }
                if (l.Count > 0)
                {
                    var last = Unpack(l[l.Count - 1]);
                    if (last.P == d.Percent && last.C == d.Charging) return;
                }
                long now = Now();
                l.Add(now * 512 + (d.Charging ? 256 : 0) + Math.Max(0, Math.Min(100, d.Percent)));
                int cut = 0;
                while (cut < l.Count && now - (l[cut] >> 9) > KeepSeconds) cut++;
                if (l.Count - cut > 4000) cut = l.Count - 4000;
                if (cut > 0) l.RemoveRange(0, cut);
                dirty = true;
                Learn(d.Key, l, d.Charging);
            }
        }

        // Samples in [from, to) plus the last sample before the interval (with its real time).
        public static List<HistSample> Range(string key, long from, long to)
        {
            lock (gate)
            {
                var res = new List<HistSample>();
                List<long> l;
                if (key == null || !fd.S.TryGetValue(key, out l)) return res;
                HistSample before = new HistSample();
                bool hasBefore = false;
                foreach (var v in l)
                {
                    var s = Unpack(v);
                    if (s.T < from) { before = s; hasBefore = true; continue; }
                    if (s.T >= to) break;
                    if (res.Count == 0 && hasBefore) { res.Add(before); hasBefore = false; }
                    res.Add(s);
                }
                if (res.Count == 0 && hasBefore) res.Add(before);
                return res;
            }
        }

        public static List<HistSample> Get(string key, double hours)
        {
            lock (gate)
            {
                var res = new List<HistSample>();
                List<long> l;
                if (key == null || !fd.S.TryGetValue(key, out l)) return res;
                long t0 = Now() - (long)(hours * 3600);
                int startIdx = -1;
                for (int i = 0; i < l.Count; i++)
                {
                    var s = Unpack(l[i]);
                    if (s.T >= t0)
                    {
                        // the sample before the window — so the chart starts at the right level
                        if (res.Count == 0 && i > 0) { var prev = Unpack(l[i - 1]); prev.T = t0; res.Add(prev); }
                        res.Add(s);
                        if (startIdx < 0) startIdx = i;
                    }
                }
                if (res.Count == 0 && l.Count > 0) { var lastS = Unpack(l[l.Count - 1]); lastS.T = t0; res.Add(lastS); }
                return res;
            }
        }

        // ---- how fast a battery drains or charges
        //
        // Rate = percent used (or gained) per hour of connected time, over the last week, in one mode.
        // Time while a device is disconnected or asleep does not count: it hardly uses the battery then, and mice
        // and keyboards sleep many times a day. (Up to 4.3.5 only short runs without sleep were measured, which
        // picked out the busiest minutes and gave 2 to 3 times too little time left.)
        // A level that jumps back up for a moment is ignored (Synapse can report 100 % for a few minutes);
        // a jump that holds (new batteries) starts the count from the new level.

        const long RateWindow = 7 * 24 * 3600;

        struct Rate
        {
            public int Change;    // percent used or gained in the window
            public double Hours;  // connected time in that mode in the window
            public double Since;  // connected time since the level last changed
            public int Step;      // smallest change seen: 1 for most, 10 for a DualSense
        }

        static Rate Measure(List<long> l, bool charging, bool connectedNow)
        {
            var r = new Rate();
            r.Step = int.MaxValue;
            long now = Now(), from = now - RateWindow;
            int n = l.Count;
            int level = -1, jump = -1;
            bool gap = false;
            double since = 0;
            for (int i = 0; i < n; i++)
            {
                var a = Unpack(l[i]);
                HistSample b;
                if (i + 1 < n) b = Unpack(l[i + 1]);
                else if (connectedNow) { b = new HistSample(); b.T = now; b.P = Offline; } // up to now
                else break;
                if (a.P == Offline) { gap = true; jump = -1; continue; }
                if (a.C != charging) { level = -1; jump = -1; since = 0; gap = false; continue; }
                // back after a gap: whatever changed meanwhile is not counted
                if (level < 0 || (gap && a.P != level)) { level = a.P; since = 0; }
                gap = false;
                bool done = charging ? a.P >= 100 : a.P <= 0;
                if (b.T > from && !done)
                {
                    double dt = (b.T - Math.Max(a.T, from)) / 3600.0;
                    r.Hours += dt;
                    since += dt;
                }
                if (b.P == Offline || b.C != charging) continue;
                if (jump >= 0)
                {
                    // the level after a jump: close to it means the jump was real
                    if (charging ? b.P <= jump + 2 : b.P >= jump - 2) level = jump;
                    jump = -1;
                }
                int delta = charging ? b.P - level : level - b.P;
                if (delta > 0)
                {
                    if (b.T > from) { r.Change += delta; r.Step = Math.Min(r.Step, delta); }
                    level = b.P;
                    since = 0;
                }
                else if (delta < -1) jump = b.P;
            }
            if (r.Step == int.MaxValue) r.Step = 1;
            r.Since = since;
            return r;
        }

        static bool Enough(Rate m, bool charging)
        {
            return m.Change >= 3 && m.Hours >= (charging ? 0.15 : 2);
        }

        // The rate is kept, so a device that was away for more than a week still gets an estimate.
        static void Learn(string key, List<long> l, bool charging)
        {
            var m = Measure(l, charging, true);
            if (!Enough(m, charging)) return;
            (charging ? fd.Charge : fd.Drain)[key] = m.Change / m.Hours;
        }

        // "≈ 14 h" of use until empty or "≈ 40 min" until full; null when there is not enough data yet.
        public static string Estimate(DeviceState d)
        {
            lock (gate)
            {
                if (d == null || !d.Connected || d.Percent < 0) return null;
                if (d.Charging ? d.Percent >= 100 : d.Percent <= 0) return null;
                List<long> l;
                fd.S.TryGetValue(d.Key, out l);
                double rate = 0, since = 0;
                int step = 1;
                if (l != null && l.Count > 0)
                {
                    var m = Measure(l, d.Charging, true);
                    since = m.Since;
                    step = m.Step;
                    if (Enough(m, d.Charging)) rate = m.Change / m.Hours;
                }
                double learned;
                if (rate <= 0 && (d.Charging ? fd.Charge : fd.Drain).TryGetValue(d.Key, out learned)) rate = learned;
                if (rate <= 0.01 || double.IsNaN(rate) || double.IsInfinity(rate)) return null;
                double hours = (d.Charging ? 100 - d.Percent : d.Percent) / rate;
                // the level sits somewhere inside its last step: take off the time spent at it, at most one step
                hours -= Math.Min(since, step / rate);
                if (hours < 0.05) hours = 0.05;
                return Format(hours);
            }
        }

        // Charging is "carried" without new samples for at most this long: while a device charges, the percent rises
        // every few minutes. A long silence means there was no data (the app was not running, etc.).
        public const long ChargeHoldSec = 40 * 60;

        // When the last charge ended and up to what percent. false — none, or charging right now.
        public static bool LastCharged(string key, out int pct, out long endedAt)
        {
            lock (gate)
            {
                pct = 0; endedAt = 0;
                List<long> l;
                if (key == null || !fd.S.TryGetValue(key, out l)) return false;
                for (int i = l.Count - 1; i >= 0; i--)
                {
                    var s = Unpack(l[i]);
                    if (!s.C || s.P == Offline) continue;
                    if (i == l.Count - 1 && (s.P >= 100 || Now() - s.T < ChargeHoldSec)) return false; // charging right now
                    pct = s.P;
                    endedAt = i + 1 < l.Count ? Unpack(l[i + 1]).T : s.T + ChargeHoldSec;
                    if (s.P < 100 && endedAt - s.T > ChargeHoldSec) { endedAt = s.T; return true; } // after a gap — the last known sample
                    // some apps drop "charging" early while the level is still rising —
                    // take the level it reached before it started to fall
                    for (int j = i + 1; j < l.Count; j++)
                    {
                        var n = Unpack(l[j]);
                        if (n.P == Offline || n.P < pct) break;
                        if (n.P > pct) { pct = n.P; endedAt = n.T; }
                    }
                    return true;
                }
                return false;
            }
        }

        // ---- import from vendor app logs (e.g. Razer Synapse logs every charge change)

        // A device got a new, more precise key (e.g. a DualSense now known by its serial): its history moves along.
        public static void Rename(string from, string to)
        {
            lock (gate)
            {
                List<long> l;
                if (fd.S.TryGetValue(from, out l) && !fd.S.ContainsKey(to)) { fd.S[to] = l; fd.S.Remove(from); dirty = true; }
                double v;
                if (fd.Drain.TryGetValue(from, out v) && !fd.Drain.ContainsKey(to)) { fd.Drain[to] = v; fd.Drain.Remove(from); }
                if (fd.Charge.TryGetValue(from, out v) && !fd.Charge.ContainsKey(to)) { fd.Charge[to] = v; fd.Charge.Remove(from); }
            }
        }

        // "Remove from the list": the device's samples and learned rates go too
        public static void Forget(string key)
        {
            lock (gate)
            {
                if (fd.S.Remove(key)) dirty = true;
                fd.Drain.Remove(key);
                fd.Charge.Remove(key);
            }
        }

        public static long ImportedOffset(string file)
        {
            lock (gate) { long v; return fd.Imported.TryGetValue(file, out v) ? v : -1; }
        }

        public static void SetImported(string file, long offset)
        {
            lock (gate) { fd.Imported[file] = offset; dirty = true; }
        }

        // Add states learned after the fact. Existing samples are kept,
        // repeats (the same level and mode in a row) are removed.
        public static void Backfill(string key, List<HistSample> states)
        {
            if (key == null || states == null || states.Count == 0) return;
            lock (gate)
            {
                List<long> l;
                if (!fd.S.TryGetValue(key, out l)) { l = new List<long>(); fd.S[key] = l; }
                long now = Now();
                var all = new List<KeyValuePair<int, HistSample>>();
                foreach (var v in l) all.Add(new KeyValuePair<int, HistSample>(0, Unpack(v)));
                foreach (var st in states)
                    if (st.T <= now && now - st.T <= KeepSeconds && st.P >= 0 && st.P <= 100) all.Add(new KeyValuePair<int, HistSample>(1, st));
                var sorted = all.OrderBy(x => x.Value.T).ThenBy(x => x.Key).Select(x => x.Value).ToList();
                var res = new List<long>();
                HistSample prev = new HistSample();
                bool has = false;
                foreach (var x in sorted)
                {
                    if (has && x.P == prev.P && x.C == prev.C) continue;
                    if (now - x.T > KeepSeconds) continue;
                    res.Add(x.T * 512 + (x.C ? 256 : 0) + x.P);
                    prev = x;
                    has = true;
                }
                fd.S[key] = res;
                dirty = true;
            }
        }

        public static string Format(double hours)
        {
            if (hours < 1)
            {
                int mins = (int)Math.Round(hours * 60);
                if (mins < 60) return L.F("t.min", Math.Max(1, mins));
                return L.F("t.h", 1);
            }
            if (hours < 10)
            {
                int h = (int)hours;
                int m = (int)Math.Round((hours - h) * 60);
                if (m == 60) { h++; m = 0; }
                return m > 0 ? L.F("t.hm", h, m) : L.F("t.h", h);
            }
            // hours of use, never days: 4 days of use can last two weeks on the calendar
            return L.F("t.h", (int)Math.Round(hours));
        }
    }
}
