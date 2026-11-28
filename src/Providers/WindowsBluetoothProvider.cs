using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Arctery
{
    // ------------------------------------------------------------------ Bluetooth Windows

    // Windows keeps the battery of a Bluetooth device as a device property (the value Settings shows). For most
    // devices it sits on the Bluetooth device itself; for some earbuds and headphones it sits on one of their
    // profile nodes (hands-free, audio). So every present device is checked, and readings are grouped per physical
    // device by its container id, named after its Bluetooth node.
    class WinBtProvider
    {
        static Guid BtClass = new Guid("e0cbf06c-cd8b-4647-bb8a-263b43f0f974");
        static readonly Native.DEVPROPKEY KBattery = new Native.DEVPROPKEY("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
        static readonly Native.DEVPROPKEY KConnected = new Native.DEVPROPKEY("83DA6326-97A6-4088-9453-A1923F573B29", 15);
        static readonly Native.DEVPROPKEY KFriendly = new Native.DEVPROPKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        static readonly Native.DEVPROPKEY KName = new Native.DEVPROPKEY("b725f130-47ef-101a-a5f1-02608c9ebac0", 10);
        static readonly Native.DEVPROPKEY KContainer = new Native.DEVPROPKEY("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);
        const uint DIGCF_ALLCLASSES = 0x4;
        readonly HashSet<string> keys = new HashSet<string>();

        public void Start() { Poller.Add("Bluetooth", Poll); }

        class Dev
        {
            public string BtInst, BtName, OtherName;
            public int Percent = -1;
            public bool? Connected;
        }

        int Poll()
        {
            var seen = new HashSet<string>();
            if (TrayApp.Settings.UseWindowsBluetooth)
            {
                IntPtr set = Native.SetupDiGetClassDevs(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, Native.DIGCF_PRESENT | DIGCF_ALLCLASSES);
                var byContainer = new Dictionary<string, Dev>();
                if (set != Native.INVALID && set != IntPtr.Zero)
                {
                    try
                    {
                        for (uint i = 0; i < 20000; i++)
                        {
                            var d = new Native.SP_DEVINFO_DATA();
                            d.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                            if (!Native.SetupDiEnumDeviceInfo(set, i, ref d)) break;
                            bool isBt = d.ClassGuid == BtClass;
                            var b = Native.GetProp(set, ref d, KBattery);
                            bool hasBattery = b != null && b.Length >= 1 && b[0] <= 100;
                            if (!isBt && !hasBattery) continue;

                            var sb = new StringBuilder(512);
                            int req;
                            string inst = Native.SetupDiGetDeviceInstanceId(set, ref d, sb, sb.Capacity, out req) ? sb.ToString() : null;
                            if (inst == null) continue;
                            var cb = Native.GetProp(set, ref d, KContainer);
                            string container = cb != null && cb.Length == 16 ? new Guid(cb).ToString() : inst;
                            if (container == "00000000-0000-0000-ffff-ffffffffffff") container = inst;   // "no container"

                            Dev dev;
                            if (!byContainer.TryGetValue(container, out dev)) byContainer[container] = dev = new Dev();
                            string name = Native.PropString(Native.GetProp(set, ref d, KFriendly))
                                          ?? Native.PropString(Native.GetProp(set, ref d, KName));
                            if (isBt)
                            {
                                // a device can have several Bluetooth nodes: the device itself (BTHENUM\DEV_..., BTHLE\DEV_...)
                                // and its services ("... Avrcp Transport"). The device node names it; the battery decides the key.
                                bool main = inst.IndexOf("\\DEV_", StringComparison.OrdinalIgnoreCase) >= 0;
                                if (dev.BtInst == null || hasBattery) dev.BtInst = inst;
                                if (name != null && (main || dev.BtName == null)) dev.BtName = name;
                                var c = Native.GetProp(set, ref d, KConnected);
                                if (c != null && c.Length > 0) dev.Connected = (dev.Connected ?? false) || c[0] != 0;
                            }
                            else if (dev.OtherName == null) dev.OtherName = name;
                            if (hasBattery && (dev.Percent < 0 || isBt)) dev.Percent = b[0];
                        }
                    }
                    finally { Native.SetupDiDestroyDeviceInfoList(set); }
                }
                foreach (var kv in byContainer)
                {
                    var dev = kv.Value;
                    if (dev.Percent < 0) continue;
                    // only Bluetooth devices: a battery on a container without a Bluetooth node belongs to another source
                    if (dev.BtInst == null) continue;
                    var st = new DeviceState();
                    st.Key = "bt:" + dev.BtInst;
                    st.Name = Clean(dev.BtName) ?? Clean(dev.OtherName) ?? "Bluetooth";
                    st.Source = "Bluetooth Windows";
                    st.Kind = KindGuess.FromText(st.Name);
                    st.Percent = dev.Percent;
                    st.Connected = dev.Connected ?? true;
                    Store.Set(st);
                    seen.Add(st.Key);
                    keys.Add(st.Key);
                }
            }
            foreach (var k in keys) if (!seen.Contains(k)) Store.SetDisconnected(k);
            return 60000;
        }

        // "Buds Hands-Free AG" → "Buds"
        static string Clean(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var suffix in new[] { " Hands-Free AG", " Hands-Free", " Stereo", " Avrcp Transport", " Audio" })
                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return name.Substring(0, name.Length - suffix.Length);
            return name;
        }
    }
}
