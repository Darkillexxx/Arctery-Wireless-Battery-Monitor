using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Arctery
{
    // "Device not shown": a plain text report of what Windows tells about the connected devices, for an issue on
    // GitHub. It lists every HID device (vendor and product id, name, which report fields it has) and every
    // Bluetooth device with its battery property, so support for a new device can be added without having it.
    // Nothing is sent: the file is saved and shown, the person decides whether to attach it.
    // Bluetooth addresses and serial numbers are left out.
    static class DeviceReport
    {
        public const string IssueUrl = "https://github.com/Darkillexxx/Arctery-Wireless-Battery-Monitor/issues/new?title=Device%20not%20shown&body=Device%20name%20and%20model%3A%0A%0AAttach%20arctery-device-report.txt%20below.";

        static volatile bool busy;

        // Off the UI thread: feature requests to a sleeping wireless device can take seconds each, and the UI
        // thread also draws the taskbar bar. done runs on the caller's thread when the report is written or failed.
        public static void CreateAndShow(Action done)
        {
            if (busy) { if (done != null) done(); return; }   // one is being made, it opens when ready
            busy = true;
            var ui = System.Threading.SynchronizationContext.Current;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                string path = Create();
                busy = false;
                // the shell calls go back to the UI thread (an STA thread, as the shell expects)
                Action finish = () =>
                {
                    if (path != null)
                    {
                        try { Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { }
                        try { Process.Start(IssueUrl); } catch { }
                    }
                    if (done != null) try { done(); } catch { }
                };
                if (ui != null) ui.Post(__ => finish(), null);
                else finish();
            });
        }

        // the report file, or null when it could not be written
        static string Create()
        {
            string path = Path.Combine(Log.Dir, "arctery-device-report.txt");
            try
            {
                Directory.CreateDirectory(Log.Dir);
                File.WriteAllText(path, Build(), new UTF8Encoding(false));
                return path;
            }
            catch (Exception ex) { Log.Write("device report: " + ex.Message); return null; }
        }

        static string Build()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Arctery " + Program.Version + " device report, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine("Windows " + Environment.OSVersion.Version + (Environment.Is64BitOperatingSystem ? ", 64-bit" : ""));
            sb.AppendLine();

            sb.AppendLine("== Shown by Arctery");
            try
            {
                foreach (var d in Store.Snapshot())
                    sb.AppendLine("  " + d.Source + " | " + Mask(d.Name) + " | " + d.Kind + " | " + (d.Connected ? d.Percent + "%" : "not connected") + (d.Charging ? ", charging" : ""));
            }
            catch (Exception ex) { sb.AppendLine("  " + ex.Message); }
            sb.AppendLine();

            sb.AppendLine("== Bluetooth and battery properties");
            try { Bluetooth(sb); } catch (Exception ex) { sb.AppendLine("  " + ex.Message); }
            sb.AppendLine();

            sb.AppendLine("== HID devices (vid:pid, top usage, name, report fields)");
            try { Hid(sb); } catch (Exception ex) { sb.AppendLine("  " + ex.Message); }
            sb.AppendLine();

            sb.AppendLine("== Xbox controllers (XInput)");
            try { Xinput(sb); } catch (Exception ex) { sb.AppendLine("  " + ex.Message); }
            sb.AppendLine();

            sb.AppendLine("== HeadsetControl");
            string hsc = HeadsetControlProvider.Find();
            sb.AppendLine("  " + (hsc == null ? "not found" : "found"));
            return sb.ToString();
        }

        // Bluetooth addresses (12 hex digits) and long hex serials are replaced
        static string Mask(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            return Regex.Replace(s, "[0-9A-Fa-f]{12,}", "…");
        }

        static readonly Guid BtClass = new Guid("e0cbf06c-cd8b-4647-bb8a-263b43f0f974");
        static readonly Native.DEVPROPKEY KBattery = new Native.DEVPROPKEY("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
        static readonly Native.DEVPROPKEY KFriendly = new Native.DEVPROPKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        static readonly Native.DEVPROPKEY KName = new Native.DEVPROPKEY("b725f130-47ef-101a-a5f1-02608c9ebac0", 10);
        static readonly Native.DEVPROPKEY KHardwareIds = new Native.DEVPROPKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 3);

        static void Bluetooth(StringBuilder sb)
        {
            IntPtr set = Native.SetupDiGetClassDevs(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, Native.DIGCF_PRESENT | 0x4);
            if (set == Native.INVALID || set == IntPtr.Zero) { sb.AppendLine("  device list unavailable"); return; }
            int n = 0;
            try
            {
                for (uint i = 0; i < 20000; i++)
                {
                    var d = new Native.SP_DEVINFO_DATA();
                    d.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                    if (!Native.SetupDiEnumDeviceInfo(set, i, ref d)) break;
                    bool isBt = d.ClassGuid == BtClass;
                    var b = Native.GetProp(set, ref d, KBattery);
                    bool bat = b != null && b.Length > 0;
                    if (!isBt && !bat) continue;
                    var isb = new StringBuilder(512);
                    int req;
                    string inst = Native.SetupDiGetDeviceInstanceId(set, ref d, isb, isb.Capacity, out req) ? isb.ToString() : "?";
                    // only the bus and the start of the id: enough to tell classic from LE and the profile node
                    string kind = inst.Split('\\')[0] + (inst.Contains("{") ? " " + inst.Substring(inst.IndexOf('{'), Math.Min(38, inst.Length - inst.IndexOf('{'))) : "");
                    string name = Native.PropString(Native.GetProp(set, ref d, KFriendly)) ?? Native.PropString(Native.GetProp(set, ref d, KName)) ?? "?";
                    string ids = Native.PropString(Native.GetProp(set, ref d, KHardwareIds));
                    sb.AppendLine("  " + (isBt ? "BT   " : "other") + " | " + Mask(name) + " | " + Mask(kind) + " | battery " + (bat ? b[0] + "%" : "none")
                                  + (ids != null && ids.Contains("VID") ? " | " + Mask(ids) : ""));
                    if (++n > 300) break;
                }
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
            if (n == 0) sb.AppendLine("  none");
        }

        static void Hid(StringBuilder sb)
        {
            var seen = new HashSet<string>();
            foreach (var path in Native.HidPaths())
            {
                string lp = path.ToLowerInvariant();
                using (var h = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) continue;
                    var attr = new Native.HIDD_ATTRIBUTES();
                    attr.Size = Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES));
                    if (!Native.HidD_GetAttributes(h, ref attr)) continue;
                    IntPtr pd;
                    if (!Native.HidD_GetPreparsedData(h, out pd)) continue;
                    try
                    {
                        var caps = new Native.HIDP_CAPS();
                        Native.HidP_GetCaps(pd, ref caps);
                        var name = new StringBuilder(128);
                        string product = Native.HidD_GetProductString(h, name, 256) ? name.ToString().Trim() : "";
                        var man = new StringBuilder(128);
                        string maker = Native.HidD_GetManufacturerString(h, man, 256) ? man.ToString().Trim() : "";
                        string bus = lp.Contains("00001124-") || lp.Contains("bthenum") ? "BT" : lp.Contains("00001812-") || lp.Contains("bthle") ? "BLE" : "USB";
                        string line = string.Format("  {0:x4}:{1:x4} {2,-4}| {3:x4}:{4:x4} | {5} {6}| in {7} out {8} feat {9}",
                            attr.VendorID, attr.ProductID, bus, caps.UsagePage, caps.Usage, maker, product,
                            caps.InputReportByteLength, caps.OutputReportByteLength, caps.FeatureReportByteLength);
                        string fields = Fields(pd, 0, caps.NumberInputValueCaps, "in") + Fields(pd, 2, caps.NumberFeatureValueCaps, "feat");
                        string all = Mask(line) + (fields.Length > 0 ? "\n      " + fields.Trim() : "");
                        // a maker's own (vendor page) feature reports often carry the battery: their bytes, read only,
                        // let the level be found by comparing reports taken with fresh and with weak batteries
                        if (caps.UsagePage >= 0xFF00 && caps.FeatureReportByteLength > 1)
                            all += Dump(h, pd, caps.NumberFeatureValueCaps, caps.FeatureReportByteLength);
                        if (seen.Add(all)) sb.AppendLine(all);
                    }
                    finally { Native.HidD_FreePreparsedData(pd); }
                }
            }
            if (seen.Count == 0) sb.AppendLine("  none");
        }

        static string Dump(Microsoft.Win32.SafeHandles.SafeFileHandle h, IntPtr pd, ushort count, ushort len)
        {
            var ids = new SortedSet<byte>();
            if (count > 0)
            {
                var raw = new byte[72 * count];
                ushort n = count;
                if (Native.HidP_GetValueCaps(2, raw, ref n, pd) == Native.HIDP_STATUS_SUCCESS)
                    for (int i = 0; i < n; i++) ids.Add(raw[i * 72 + 2]);
            }
            var sb = new StringBuilder();
            foreach (byte id in ids.Take(8))
            {
                var buf = new byte[len];
                buf[0] = id;
                bool ok;
                try { ok = Native.HidD_GetFeature(h, buf, buf.Length); } catch { ok = false; }
                sb.Append("\n      feature #" + id + ": " + (ok ? BitConverter.ToString(buf).Replace("-", " ") : "no answer"));
            }
            return sb.ToString();
        }

        // the value fields of one report type, as page:usage(report id), at most 24
        static string Fields(IntPtr pd, int type, ushort count, string label)
        {
            if (count == 0) return "";
            var raw = new byte[72 * count];
            ushort n = count;
            if (Native.HidP_GetValueCaps(type, raw, ref n, pd) != Native.HIDP_STATUS_SUCCESS) return "";
            var list = new List<string>();
            for (int i = 0; i < n && list.Count < 24; i++)
            {
                int o = i * 72;
                ushort page = BitConverter.ToUInt16(raw, o);
                byte id = raw[o + 2];
                bool range = raw[o + 12] != 0;
                ushort u0 = BitConverter.ToUInt16(raw, o + 56), u1 = range ? BitConverter.ToUInt16(raw, o + 58) : u0;
                list.Add(string.Format("{0:x}:{1:x}{2}#{3}", page, u0, u1 != u0 ? "-" + u1.ToString("x") : "", id));
            }
            return label + " " + string.Join(" ", list.Distinct().ToArray()) + "  ";
        }

        static void Xinput(StringBuilder sb)
        {
            for (uint i = 0; i < 4; i++)
            {
                Native.XINPUT_BATTERY_INFORMATION b;
                uint r;
                try { r = Native.XInputGetBatteryInformation(i, 0, out b); }
                catch (Exception ex) { sb.AppendLine("  unavailable: " + ex.GetType().Name); return; }
                sb.AppendLine("  slot " + (i + 1) + ": " + (r != 0 ? "empty" : "type " + b.BatteryType + ", level " + b.BatteryLevel));
            }
        }
    }
}
