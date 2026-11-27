using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Arctery
{
    static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "Arctery";

        public static void Apply(bool on)
        {
            if (TrayApp.TestMode) return;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (k == null) return;
                    // a copy started straight from a zip (Windows unpacks it into Temp) would leave a dead entry behind
                    string exe = Application.ExecutablePath;
                    bool temp = exe.StartsWith(System.IO.Path.GetTempPath(), StringComparison.OrdinalIgnoreCase);
                    if (on && !temp) k.SetValue(ValueName, "\"" + exe + "\" --autostart");
                    else if (k.GetValue(ValueName) != null) k.DeleteValue(ValueName, false);
                }
            }
            catch (Exception ex) { Log.Write("Autostart: " + ex.Message); }
        }
    }
}
