using System;
using System.Collections.Generic;

namespace Arctery
{
    // ------------------------------------------------------------------ Xbox controllers (XInput)

    // Windows reports the battery of Xbox controllers (and controllers that work like one) through XInput.
    // It gives four steps, not a percentage: empty, low, medium, full. They are shown as 5, 20, 60 and 100%,
    // so the low and critical notifications fire at the right moments. A wired controller has no battery.
    class XboxProvider
    {
        public const string Src = "Xbox";
        const byte TypeDisconnected = 0, TypeWired = 1, TypeUnknown = 0xFF;
        static readonly int[] Levels = { 5, 20, 60, 100 };
        readonly HashSet<string> keys = new HashSet<string>();
        bool unavailable;

        public void Start() { Poller.Add("Xbox", Poll); }

        int Poll()
        {
            var seen = new HashSet<string>();
            if (TrayApp.Settings.UseXbox && !unavailable)
            {
                int n = 0;
                for (uint i = 0; i < 4; i++)
                {
                    Native.XINPUT_BATTERY_INFORMATION b;
                    uint r;
                    try { r = Native.XInputGetBatteryInformation(i, 0, out b); }
                    catch (DllNotFoundException) { unavailable = true; Log.Write("Xbox: XInput 1.4 is not available"); break; }
                    catch (EntryPointNotFoundException) { unavailable = true; break; }
                    if (r != 0 || b.BatteryType == TypeDisconnected || b.BatteryType == TypeWired || b.BatteryType == TypeUnknown) continue;
                    n++;
                    var d = new DeviceState();
                    // XInput knows controllers only by slot (1 to 4); the slot is kept as long as the controller stays on
                    d.Key = "xbox:" + (i + 1);
                    d.Name = n > 1 || i > 0 ? "Xbox Controller " + (i + 1) : "Xbox Controller";
                    d.Source = Src;
                    d.Kind = DevKind.Gamepad;
                    d.Percent = Levels[Math.Min(3, (int)b.BatteryLevel)];
                    d.Connected = true;
                    Store.Set(d);
                    seen.Add(d.Key);
                    keys.Add(d.Key);
                }
            }
            foreach (var k in keys) if (!seen.Contains(k)) Store.SetDisconnected(k);
            return seen.Count > 0 ? 30000 : 15000;
        }
    }
}
