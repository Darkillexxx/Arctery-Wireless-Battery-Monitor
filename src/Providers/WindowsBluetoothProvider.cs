using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Arctery
{
    // ------------------------------------------------------------------ Bluetooth Windows

    class WinBtProvider
    {
        static Guid BtClass = new Guid("e0cbf06c-cd8b-4647-bb8a-263b43f0f974");
        static readonly Native.DEVPROPKEY KBattery = new Native.DEVPROPKEY("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
        static readonly Native.DEVPROPKEY KConnected = new Native.DEVPROPKEY("83DA6326-97A6-4088-9453-A1923F573B29", 15);
        static readonly Native.DEVPROPKEY KFriendly = new Native.DEVPROPKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        static readonly Native.DEVPROPKEY KName = new Native.DEVPROPKEY("b725f130-47ef-101a-a5f1-02608c9ebac0", 10);
        readonly HashSet<string> keys = new HashSet<string>();

        public void Start() { Poller.Add("Bluetooth", Poll); }

        int Poll()
        {
            var seen = new HashSet<string>();
            if (TrayApp.Settings.UseWindowsBluetooth)
            {
                IntPtr set = Native.SetupDiGetClassDevs(ref BtClass, IntPtr.Zero, IntPtr.Zero, Native.DIGCF_PRESENT);
                if (set != Native.INVALID && set != IntPtr.Zero)
                {
                    try
                    {
                        for (uint i = 0; i < 4096; i++)
                        {
                            var d = new Native.SP_DEVINFO_DATA();
                            d.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                            if (!Native.SetupDiEnumDeviceInfo(set, i, ref d)) break;
                            var b = Native.GetProp(set, ref d, KBattery);
                            if (b == null || b.Length < 1 || b[0] > 100) continue;
                            var c = Native.GetProp(set, ref d, KConnected);
                            bool connected = c == null || c.Length == 0 || c[0] != 0;
                            string name = Native.PropString(Native.GetProp(set, ref d, KFriendly))
                                          ?? Native.PropString(Native.GetProp(set, ref d, KName)) ?? "Bluetooth";
                            var sb = new StringBuilder(512);
                            int req;
                            string inst = Native.SetupDiGetDeviceInstanceId(set, ref d, sb, sb.Capacity, out req) ? sb.ToString() : name;

                            var st = new DeviceState();
                            st.Key = "bt:" + inst;
                            st.Name = name;
                            st.Source = "Bluetooth Windows";
                            st.Kind = KindGuess.FromText(name);
                            st.Percent = b[0];
                            st.Connected = connected;
                            Store.Set(st);
                            seen.Add(st.Key);
                            keys.Add(st.Key);
                        }
                    }
                    finally { Native.SetupDiDestroyDeviceInfoList(set); }
                }
            }
            foreach (var k in keys) if (!seen.Contains(k)) Store.SetDisconnected(k);
            return 60000;
        }
    }
}
