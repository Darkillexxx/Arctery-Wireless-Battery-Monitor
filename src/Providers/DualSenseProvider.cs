using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Arctery
{
    // ------------------------------------------------------------------ DualSense (HID)

    class DualSenseProvider
    {
        readonly HashSet<string> keys = new HashSet<string>();

        public void Start() { Poller.Add("DualSense", Poll); }

        int Poll()
        {
            var seen = new HashSet<string>();
            int n = 0;
            if (!TrayApp.Settings.UseDualSense) return 5000;
            foreach (var path in Native.HidPaths())
            {
                string lp = path.ToLowerInvariant();
                if (!lp.Contains("054c")) continue;
                bool edge = lp.Contains("0df2");
                if (!edge && !lp.Contains("0ce6")) continue;
                string serial;
                var d = ReadController(path, edge, out serial);
                if (d == null) continue;
                n++;
                // the controller's own serial (its MAC address) — two controllers never swap names or history;
                // without one, the order they were found in
                string baseKey = "dualsense" + (edge ? "-edge" : "");
                d.Key = serial != null ? baseKey + ":" + serial : baseKey + (n > 1 ? "-" + n : "");
                seen.Add(d.Key);
                keys.Add(d.Key);
                Store.Set(d);
            }
            foreach (var k in keys) if (!seen.Contains(k)) Store.SetDisconnected(k);
            // one HID report is cheap: every 15 s, so plugging in the cable shows up quickly
            return 15000;
        }

        static DeviceState ReadController(string path, bool edge, out string serial)
        {
            serial = null;
            var h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h.IsInvalid)
            {
                h.Dispose();
                h = Native.CreateFile(path, Native.GENERIC_READ, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                    IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            }
            using (h)
            {
                if (h.IsInvalid) return null;
                var attr = new Native.HIDD_ATTRIBUTES();
                attr.Size = Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES));
                if (!Native.HidD_GetAttributes(h, ref attr) || attr.VendorID != 0x054C) return null;
                var sn = new StringBuilder(128);
                if (Native.HidD_GetSerialNumberString(h, sn, 256))
                {
                    string clean = new string(sn.ToString().Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
                    if (clean.Length >= 6) serial = clean;
                }

                IntPtr pd;
                if (!Native.HidD_GetPreparsedData(h, out pd)) return null;
                var caps = new Native.HIDP_CAPS();
                try { Native.HidP_GetCaps(pd, ref caps); }
                finally { Native.HidD_FreePreparsedData(pd); }
                int inLen = caps.InputReportByteLength;
                if (inLen < 10) return null;
                bool bt = inLen >= 78;

                byte status;
                bool ok = TryReadStatus(h, inLen, bt, out status);
                if (!ok && bt && TrayApp.Settings.DualSenseExtended)
                {
                    // Over Bluetooth the controller reports battery only in extended mode; requesting feature report 0x05 enables it (Steam does the same).
                    var f = new byte[Math.Max((int)caps.FeatureReportByteLength, 41)];
                    f[0] = 0x05;
                    Native.HidD_GetFeature(h, f, f.Length);
                    ok = TryReadStatus(h, inLen, bt, out status);
                }

                var d = new DeviceState();
                d.Name = edge ? "DualSense Edge" : "DualSense";
                d.Source = "DualSense (" + (bt ? "Bluetooth" : "USB") + ")";
                d.Kind = DevKind.Gamepad;
                d.Connected = true;
                if (ok)
                {
                    int lvl = status & 0x0F;
                    int cs = status >> 4;
                    if (cs == 2) { d.Percent = 100; d.Charging = false; }
                    else { d.Percent = Math.Min(lvl * 10 + 5, 100); d.Charging = cs == 1; }
                }
                return d;
            }
        }

        static bool TryReadStatus(SafeFileHandle h, int len, bool bt, out byte status)
        {
            status = 0;
            var buf = new byte[len];
            for (int i = 0; i < 10; i++)
            {
                int n = ReadReport(h, buf, 400);
                if (n <= 0) return false;
                if (!bt && buf[0] == 0x01 && n > 53) { status = buf[53]; return true; }
                if (bt && buf[0] == 0x31 && n > 54) { status = buf[54]; return true; }
            }
            return false;
        }

        static int ReadReport(SafeFileHandle h, byte[] dst, uint timeoutMs)
        {
            int len = dst.Length;
            IntPtr buf = Marshal.AllocHGlobal(len);
            IntPtr ov = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
            IntPtr ev = Native.CreateEvent(IntPtr.Zero, true, false, null);
            try
            {
                var o = new NativeOverlapped();
                o.EventHandle = ev;
                Marshal.StructureToPtr(o, ov, false);
                uint n;
                if (!Native.ReadFile(h, buf, (uint)len, IntPtr.Zero, ov))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != 997) return -1; // ERROR_IO_PENDING
                    if (Native.WaitForSingleObject(ev, timeoutMs) != 0)
                    {
                        Native.CancelIo(h);
                        Native.GetOverlappedResult(h, ov, out n, true);
                        return -1;
                    }
                }
                if (!Native.GetOverlappedResult(h, ov, out n, false)) return -1;
                Marshal.Copy(buf, dst, 0, Math.Min((int)n, len));
                return (int)n;
            }
            finally
            {
                if (ev != IntPtr.Zero) Native.CloseHandle(ev);
                Marshal.FreeHGlobal(ov);
                Marshal.FreeHGlobal(buf);
            }
        }
    }
}
