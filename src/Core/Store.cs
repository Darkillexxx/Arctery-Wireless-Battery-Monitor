using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Arctery
{
    static class Store
    {
        static readonly object sync = new object();
        static readonly Dictionary<string, DeviceState> devices = new Dictionary<string, DeviceState>();

        static int version;

        // Grows only on a real data change — the UI uses it to decide whether to redraw.
        public static int Version { get { return Thread.VolatileRead(ref version); } }

        // Source is turned off in settings — its devices are not shown at all.
        public static bool Allowed(string source)
        {
            var st = TrayApp.Settings;
            if (st == null || source == null) return true;
            if (source.StartsWith("Logitech")) return st.UseGHub;
            if (source.StartsWith("Razer")) return st.UseRazer;
            if (source.StartsWith("DualSense")) return st.UseDualSense;
            if (source.StartsWith("Bluetooth")) return st.UseWindowsBluetooth;
            if (source.StartsWith(HidBatteryProvider.Src)) return st.UseHid;
            if (source.StartsWith(XboxProvider.Src)) return st.UseXbox;
            if (source.StartsWith(HeadsetControlProvider.Src)) return st.UseHeadsetControl;
            return true;
        }

        // "Remove from the list": a device that is not connected is dropped and stays away while its source reports it
        // as off (G HUB, Synapse and Bluetooth list devices that are off). Once it connects, it is back as a new device.
        static readonly List<string> forgotten = new List<string>();
        static int forgottenVersion;
        const int MaxForgotten = 200;

        public static int ForgottenVersion { get { return Thread.VolatileRead(ref forgottenVersion); } }

        public static List<string> Forgotten()
        {
            lock (sync) return new List<string>(forgotten);
        }

        // on start, from the settings
        public static void SetForgotten(IEnumerable<string> keys)
        {
            lock (sync)
            {
                forgotten.Clear();
                if (keys != null) foreach (var k in keys) if (k != null && !forgotten.Contains(k)) forgotten.Add(k);
            }
        }

        public static bool Remove(string key)
        {
            lock (sync)
            {
                DeviceState d;
                if (devices.TryGetValue(key, out d) && d.Connected) return false;
                devices.Remove(key);
                pendingGone.Remove(key);
                pendingCharge.Remove(key);
                pendingLevel.Remove(key);
                forgotten.Remove(key);
                forgotten.Add(key);
                if (forgotten.Count > MaxForgotten) forgotten.RemoveRange(0, forgotten.Count - MaxForgotten);
                Interlocked.Increment(ref forgottenVersion);
                Interlocked.Increment(ref version);
                return true;
            }
        }

        // A source was turned off or on in settings. Its devices are only hidden (Snapshot skips them), not
        // forgotten: turned back on, they are there at once, without waiting for the source to report a change.
        public static void Purge()
        {
            lock (sync)
            {
                foreach (var k in pendingGone.Keys.Where(k => !Allowed(pendingGone[k].Value.Source)).ToList()) pendingGone.Remove(k);
                foreach (var k in pendingCharge.Keys.Where(k => !devices.ContainsKey(k) || !Allowed(devices[k].Source)).ToList()) pendingCharge.Remove(k);
                foreach (var k in pendingLevel.Keys.Where(k => !devices.ContainsKey(k) || !Allowed(devices[k].Source)).ToList()) pendingLevel.Remove(k);
                Interlocked.Increment(ref version);
            }
        }

        // When a cable is plugged in, vendor apps toggle "charging / not charging" for a while (Synapse: for up to
        // 20 seconds). "Charging" is shown once it has held for a second, "not charging" once it has held for 10.
        const int ChargeOnMs = 1000, ChargeOffMs = 10000;
        static readonly Dictionary<string, KeyValuePair<bool, DateTime>> pendingCharge = new Dictionary<string, KeyValuePair<bool, DateTime>>();
        // A disconnect is shown only if the device has not come back within 5 seconds.
        const int GoneSettleMs = 5000;
        static readonly Dictionary<string, KeyValuePair<DateTime, DeviceState>> pendingGone = new Dictionary<string, KeyValuePair<DateTime, DeviceState>>();

        // A battery level does not move by more than a percent in a few seconds. When a cable is pulled,
        // G HUB briefly reports 100% and then counts down one percent a second to the real level. A jump of
        // more than 1% is shown only after it has held for 15 seconds, so such a burst is never shown or recorded.
        const int LevelSettleMs = 15000;
        static readonly Dictionary<string, KeyValuePair<int, DateTime>> pendingLevel = new Dictionary<string, KeyValuePair<int, DateTime>>();

        // The settle times above are measured in UTC: local time can go back an hour (daylight saving) or more
        // (a time zone change), and a change would then stay pending until the clock caught up.
        public static void CommitPending()
        {
            lock (sync)
            {
                var now = DateTime.UtcNow;
                foreach (var k in pendingLevel.Keys.ToList())
                {
                    var pl = pendingLevel[k];
                    if ((now - pl.Value).TotalMilliseconds < LevelSettleMs) continue;
                    pendingLevel.Remove(k);
                    DeviceState cur;
                    if (devices.TryGetValue(k, out cur) && cur.Connected && cur.Percent != pl.Key)
                    {
                        cur.Percent = pl.Key;
                        Interlocked.Increment(ref version);
                    }
                }
                foreach (var k in pendingGone.Keys.ToList())
                {
                    var pg = pendingGone[k];
                    if ((now - pg.Key).TotalMilliseconds < GoneSettleMs) continue;
                    pendingGone.Remove(k);
                    var st = pg.Value;
                    if (!st.Connected) st.Charging = false;
                    devices[k] = st;
                    pendingCharge.Remove(k);
                    Interlocked.Increment(ref version);
                }
                if (pendingCharge.Count == 0) return;
                foreach (var k in pendingCharge.Keys.ToList())
                {
                    var pc = pendingCharge[k];
                    if ((now - pc.Value).TotalMilliseconds < (pc.Key ? ChargeOnMs : ChargeOffMs)) continue;
                    pendingCharge.Remove(k);
                    DeviceState cur;
                    if (devices.TryGetValue(k, out cur) && cur.Charging != pc.Key)
                    {
                        cur.Charging = pc.Key;
                        Interlocked.Increment(ref version);
                    }
                }
            }
        }

        public static void Set(DeviceState d)
        {
            if (!Allowed(d.Source)) return;
            var c = d.Clone();
            c.Updated = DateTime.Now;
            lock (sync)
            {
                if (forgotten.Contains(c.Key))
                {
                    if (!c.Connected) return;   // removed by the user and still off
                    forgotten.Remove(c.Key);    // in use again: back as a new device
                    Interlocked.Increment(ref forgottenVersion);
                }
                DeviceState old;
                // a brief "disconnected" / "no data" (switch to wired, reconnect) is not shown
                devices.TryGetValue(c.Key, out old);
                if (old != null && old.Connected && old.Percent >= 0 && (!c.Connected || c.Percent < 0))
                {
                    KeyValuePair<DateTime, DeviceState> pg;
                    DateTime since = pendingGone.TryGetValue(c.Key, out pg) ? pg.Key : DateTime.UtcNow;
                    pendingGone[c.Key] = new KeyValuePair<DateTime, DeviceState>(since, c);
                    return;
                }
                pendingGone.Remove(c.Key);
                if (old != null && old.Connected && old.Percent >= 0 && c.Connected && c.Percent >= 0 && Math.Abs(c.Percent - old.Percent) > 1)
                {
                    KeyValuePair<int, DateTime> pl;
                    if (!pendingLevel.TryGetValue(c.Key, out pl) || pl.Key != c.Percent)
                        pendingLevel[c.Key] = new KeyValuePair<int, DateTime>(c.Percent, DateTime.UtcNow);
                    c.Percent = old.Percent; // keep showing the previous level for now
                }
                else pendingLevel.Remove(c.Key);
                if (old != null && old.Connected && c.Connected && old.Charging != c.Charging)
                {
                    KeyValuePair<bool, DateTime> pc;
                    if (!pendingCharge.TryGetValue(c.Key, out pc) || pc.Key != c.Charging)
                        pendingCharge[c.Key] = new KeyValuePair<bool, DateTime>(c.Charging, DateTime.UtcNow);
                    c.Charging = old.Charging; // keep showing the previous value for now
                }
                else pendingCharge.Remove(c.Key);
                bool same = devices.TryGetValue(c.Key, out old) && old.Name == c.Name && old.Source == c.Source &&
                            old.Kind == c.Kind && old.Percent == c.Percent && old.Charging == c.Charging && old.Connected == c.Connected;
                devices[c.Key] = c;
                if (!same) Interlocked.Increment(ref version);
            }
        }

        public static void SetDisconnected(string key)
        {
            lock (sync)
            {
                DeviceState d;
                if (devices.TryGetValue(key, out d) && d.Connected && !pendingGone.ContainsKey(key))
                {
                    var c = d.Clone();
                    c.Connected = false;
                    pendingGone[key] = new KeyValuePair<DateTime, DeviceState>(DateTime.UtcNow, c);
                }
            }
        }

        // Whether a source with this name is delivering devices (the generic sources skip what it already covers).
        public static bool HasSource(string prefix)
        {
            lock (sync) return devices.Values.Any(x => x.Source != null && x.Source.StartsWith(prefix, StringComparison.Ordinal) && Allowed(x.Source));
        }

        public static List<DeviceState> Snapshot()
        {
            lock (sync) return devices.Values.Where(x => Allowed(x.Source)).Select(x => x.Clone()).ToList();
        }
    }
}
