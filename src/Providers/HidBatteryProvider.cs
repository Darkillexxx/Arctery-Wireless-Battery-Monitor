using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Arctery
{
    // ------------------------------------------------------------------ USB receivers (standard HID battery)

    // Many wireless mice, keyboards and headsets of smaller brands come with a USB receiver and no app that
    // Arctery could ask. Some of them still report the battery the way the USB HID standard describes it:
    // "Battery Strength" (Generic Device Controls page) or "Absolute State Of Charge" / "Remaining Capacity"
    // (Battery System page). This source looks for those fields on every connected HID device and reads them.
    // Devices with their own source (Logitech, Razer, DualSense) and Bluetooth devices (Windows already reports
    // those) are skipped, so nothing is shown twice.
    class HidBatteryProvider
    {
        public const string Src = "USB HID";
        const ushort PageGdc = 0x06, UsageBattery = 0x20;
        const ushort PageBattery = 0x85, UsageAbsCharge = 0x65, UsageRemaining = 0x66, UsageCharging = 0x44;
        const ushort PagePowerDevice = 0x84;   // a UPS: its battery is not a wireless device
        const int Input = 0, Feature = 2;

        readonly HashSet<string> keys = new HashSet<string>();
        // paths without any battery field: not opened again until the device list changes
        readonly HashSet<string> noBattery = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void Start()
        {
            var t = new Thread(Loop, 256 * 1024);
            t.IsBackground = true;
            t.Name = "HID battery";
            t.Start();
        }

        void Loop()
        {
            Thread.Sleep(3000);
            while (true)
            {
                int wait = 60000;
                try { wait = Poll(); }
                catch (Exception ex) { Log.Write("HID battery: " + ex.Message); }
                Thread.Sleep(wait);
            }
        }

        class Found
        {
            public string Key, Name;
            public int Percent;
            public bool Charging;
            public ushort Vid, Pid;
        }

        int Poll()
        {
            var seen = new HashSet<string>();
            if (TrayApp.Settings.UseHid)
            {
                var paths = Native.HidPaths();
                var present = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
                noBattery.RemoveWhere(p => !present.Contains(p));
                // what the other collections of the same device are (mouse, keyboard...) helps to pick the icon
                var usages = new Dictionary<string, HashSet<int>>();
                var found = new List<Found>();
                foreach (var path in paths)
                {
                    string lp = path.ToLowerInvariant();
                    // Bluetooth: Windows reports these, the Bluetooth source shows them
                    if (lp.Contains("00001124-0000-1000-8000-00805f9b34fb") || lp.Contains("00001812-0000-1000-8000-00805f9b34fb")
                        || lp.Contains("bthenum") || lp.Contains("bthledevice")) continue;
                    if (Skip(lp)) continue;
                    var f = Read(path, usages);
                    if (f != null) found.Add(f);
                }
                foreach (var f in found)
                {
                    if (seen.Contains(f.Key)) continue;
                    var d = new DeviceState();
                    d.Key = f.Key;
                    d.Source = Src;
                    // no product string: no name, the UI shows the localized kind (TrayApp.BaseName)
                    d.Name = f.Name ?? "";
                    d.Kind = KindGuess.FromText(d.Name);
                    if (d.Kind == DevKind.Other)
                    {
                        HashSet<int> u;
                        if (usages.TryGetValue(VidPid(f.Vid, f.Pid), out u)) d.Kind = FromUsages(u);
                    }
                    d.Percent = f.Percent;
                    d.Charging = f.Charging;
                    d.Connected = true;
                    Store.Set(d);
                    seen.Add(d.Key);
                    keys.Add(d.Key);
                }
                if (found.Count > 0 && seen.Count != lastCount) Log.Write("HID battery: " + seen.Count + " device(s)");
                lastCount = seen.Count;
            }
            foreach (var k in keys) if (!seen.Contains(k)) Store.SetDisconnected(k);
            return seen.Count > 0 ? 30000 : 60000;
        }

        int lastCount = -1;

        // Devices another source already covers.
        static bool Skip(string lp)
        {
            if (lp.Contains("vid_054c")) return true;                                   // Sony: the DualSense source
            if (lp.Contains("vid_046d") && Store.HasSource("Logitech")) return true;   // G HUB is reporting
            if (lp.Contains("vid_1532") && Store.HasSource("Razer")) return true;      // Synapse is reporting
            return false;
        }

        static string VidPid(ushort v, ushort p) { return v.ToString("x4") + p.ToString("x4"); }

        static DevKind FromUsages(HashSet<int> u)
        {
            bool mouse = u.Contains(0x10002), kbd = u.Contains(0x10006);
            if (u.Contains(0x10004) || u.Contains(0x10005)) return DevKind.Gamepad;
            if (u.Contains(0xB0005) || u.Contains(0xB0001)) return DevKind.Headset;   // telephony headset / phone
            if (mouse && !kbd) return DevKind.Mouse;
            if (kbd && !mouse) return DevKind.Keyboard;
            return DevKind.Other;
        }

        Found Read(string path, Dictionary<string, HashSet<int>> usages)
        {
            // no read or write access: Windows keeps mouse and keyboard collections to itself, but lets anyone
            // ask for the descriptor and for feature and input reports
            using (var h = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                var attr = new Native.HIDD_ATTRIBUTES();
                attr.Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES));
                if (!Native.HidD_GetAttributes(h, ref attr)) return null;
                IntPtr pd;
                if (!Native.HidD_GetPreparsedData(h, out pd)) return null;
                try
                {
                    var caps = new Native.HIDP_CAPS();
                    if (Native.HidP_GetCaps(pd, ref caps) != Native.HIDP_STATUS_SUCCESS) return null;
                    string vp = VidPid(attr.VendorID, attr.ProductID);
                    HashSet<int> u;
                    if (!usages.TryGetValue(vp, out u)) usages[vp] = u = new HashSet<int>();
                    u.Add(caps.UsagePage << 16 | caps.Usage);
                    if (caps.UsagePage == PagePowerDevice || noBattery.Contains(path)) return null;

                    int pct; bool charging;
                    // one flag per report type: the input pass must not clear a battery field the feature pass found
                    // (a sleeping device answers 0 there, and the path would be ignored until it is unplugged)
                    bool hasF, hasI = false;
                    if (TryType(h, pd, Feature, caps.NumberFeatureValueCaps, caps.FeatureReportByteLength, out pct, out charging, out hasF)
                        || TryType(h, pd, Input, caps.NumberInputValueCaps, caps.InputReportByteLength, out pct, out charging, out hasI))
                    {
                        var f = new Found();
                        f.Vid = attr.VendorID;
                        f.Pid = attr.ProductID;
                        f.Percent = pct;
                        f.Charging = charging;
                        f.Name = Str(h, Native.HidD_GetProductString);
                        string serial = Str(h, Native.HidD_GetSerialNumberString);
                        serial = serial == null ? null : new string(serial.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
                        f.Key = "hid:" + vp + (string.IsNullOrEmpty(serial) ? "" : ":" + serial);
                        return f;
                    }
                    if (!hasF && !hasI) noBattery.Add(path);
                    return null;
                }
                finally { Native.HidD_FreePreparsedData(pd); }
            }
        }

        delegate bool StrFn(SafeFileHandle h, StringBuilder sb, int bytes);

        static string Str(SafeFileHandle h, StrFn fn)
        {
            var sb = new StringBuilder(128);
            try { if (fn(h, sb, 256)) { string s = sb.ToString().Trim(); return s.Length > 0 ? s : null; } }
            catch { }
            return null;
        }

        // Looks for a battery field among the value caps of one report type and reads it.
        // has: the device describes a battery field at all (even if reading it failed this time).
        static bool TryType(SafeFileHandle h, IntPtr pd, int type, ushort count, ushort reportLen, out int pct, out bool charging, out bool has)
        {
            pct = -1; charging = false; has = false;
            if (count == 0 || reportLen == 0) return false;
            var raw = new byte[72 * count];
            ushort n = count;
            if (Native.HidP_GetValueCaps(type, raw, ref n, pd) != Native.HIDP_STATUS_SUCCESS) return false;
            for (int i = 0; i < n; i++)
            {
                int o = i * 72;
                ushort page = BitConverter.ToUInt16(raw, o);
                byte reportId = raw[o + 2];
                ushort link = BitConverter.ToUInt16(raw, o + 6);
                bool isRange = raw[o + 12] != 0;
                int lmin = BitConverter.ToInt32(raw, o + 40), lmax = BitConverter.ToInt32(raw, o + 44);
                ushort bits = BitConverter.ToUInt16(raw, o + 18);
                ushort umin = BitConverter.ToUInt16(raw, o + 56), umax = isRange ? BitConverter.ToUInt16(raw, o + 58) : umin;
                ushort usage = 0;
                if (page == PageGdc && UsageBattery >= umin && UsageBattery <= umax)
                {
                    usage = UsageBattery;
                    // Windows sign-extends the logical limits: a one-byte "Logical Maximum (0xFF)" of the 0..255
                    // battery strength field arrives as -1. With a non-negative minimum it is meant unsigned (Linux
                    // reads it the same way). Battery System page fields keep the signed value: there a -1 maximum
                    // has always meant a plain percent, see the 0..100 fallback below.
                    if (lmin >= 0 && lmax < lmin && bits > 0 && bits < 32) lmax = (int)((uint)lmax & ((1u << bits) - 1));
                }
                else if (page == PageBattery && UsageAbsCharge >= umin && UsageAbsCharge <= umax) usage = UsageAbsCharge;
                else if (page == PageBattery && UsageRemaining >= umin && UsageRemaining <= umax && lmax <= 100) usage = UsageRemaining;
                if (usage == 0) continue;
                has = true;

                var buf = new byte[reportLen];
                buf[0] = reportId;
                bool ok = type == Feature ? Native.HidD_GetFeature(h, buf, buf.Length) : Native.HidD_GetInputReport(h, buf, buf.Length);
                if (!ok) continue;
                uint v;
                if (Native.HidP_GetUsageValue(type, page, link, usage, out v, pd, buf, (uint)buf.Length) != Native.HIDP_STATUS_SUCCESS) continue;
                long val = v;
                if (lmax <= lmin || lmin < 0) { lmin = 0; lmax = 100; }
                if (val < lmin || val > lmax) continue;
                int p = (int)Math.Round((val - lmin) * 100.0 / (lmax - lmin));
                // 0 is what receivers answer when nothing is paired or the device sleeps: not a real reading
                if (p <= 0 || p > 100) continue;
                pct = p;
                // "charging" from the Battery System page, when the same report carries it
                var list = new ushort[16];
                uint ln = (uint)list.Length;
                if (Native.HidP_GetUsages(type, PageBattery, 0, list, ref ln, pd, buf, (uint)buf.Length) == Native.HIDP_STATUS_SUCCESS)
                    for (int k = 0; k < ln; k++) if (list[k] == UsageCharging) charging = true;
                return true;
            }
            return false;
        }
    }
}
