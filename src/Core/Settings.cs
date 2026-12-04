using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Arctery
{
    // ------------------------------------------------------------------ settings

    public class DeviceSettings
    {
        public string CustomName { get; set; }
        public string Icon { get; set; }        // auto, mouse, keyboard, headset, headset2, gamepad, speaker, phone, pen, bluetooth, device, custom
        public string CustomImage { get; set; } // path to the image for Icon == "custom"
        public string CustomText { get; set; }  // 1–2 characters for Icon == "text"
        public string IconId { get; set; }      // "" — auto; "lucide:mouse", "tabler:…", "fluent:…", "text", "custom"
        public string IconColor { get; set; }   // "" — auto (white/black), "accent", "level", "#RRGGBB"
        public string LastIcon { get; set; }    // the last gallery icon — comes back after trying Text or Image
        public string LastLucide { get; set; }  // versions before 4 remembered a pick per icon tab; moved to LastIcon
        public string LastTabler { get; set; }
        public string LastFluent { get; set; }
        public string Style { get; set; }       // "" (default), combo, number, ring
        public bool Hidden { get; set; }
        public string LastName { get; set; }
        public string Source { get; set; }
        public string Kind { get; set; }

        public DeviceSettings()
        {
            Icon = "auto";
            Style = "";
        }
    }

    public class AppSettings
    {
        public bool Autostart { get; set; }
        public bool Notify { get; set; }
        // Fixed levels: "low" at 20 % and below, "critical" at 5 % and below. Older versions let the user move them;
        // a value saved by them is ignored.
        // seconds a notification card stays (a fixed time, or 7 after the user is back)
        [ScriptIgnore] public int ToastSeconds { get { int n; return int.TryParse(ToastStay, out n) && n > 0 ? n : 7; } }
        [ScriptIgnore] public int LowThreshold { get { return 20; } }
        [ScriptIgnore] public int CritLevel { get { return 5; } }
        public bool HideDisconnected { get; set; }
        public bool DualSenseExtended { get; set; }
        public bool UseWindowsBluetooth { get; set; }
        public string DefaultStyle { get; set; }
        public string ChartRange { get; set; }    // battery chart: "24h" (default) or "7d"
        public int SettingsVersion { get; set; }
        public string DisplayMode { get; set; }  // panel — the wide bar on the taskbar, tray — tray icons, both — both
        public bool PanelShowBar { get; set; }
        public int PanelOffset { get; set; }     // bar offset (px) from the default spot; changed by dragging
        public string PanelSize { get; set; }    // compact, normal, large
        public string PanelBar { get; set; }     // bar, battery, none
        public string PanelNumberColor { get; set; } // level, white, accent, #RRGGBB
        public string PanelNumberCustom { get; set; } // the last custom percent color — kept when switching
        public bool PanelPercentSign { get; set; }
        public bool PanelAnimate { get; set; }   // bar animation while charging
        public string Accent { get; set; }       // "" — Windows accent color, otherwise #RRGGBB
        public string DefaultIconPack { get; set; } // lucide, tabler, fluent
        public bool NotifyCritical { get; set; }
        public bool NotifyFull { get; set; }
        public int FullAt { get; set; }          // "charged" notification at this level: 80 to 100 in steps of 5
        public string ToastStay { get; set; }    // how long a notification stays: seconds ("3"…"30"), "back" (until the user is back), "close"
        public bool HoldInGames { get; set; }    // hold notifications while something runs full screen (a game, a presentation)
        [ScriptIgnore] public int ChargeTarget { get { int v = (int)Math.Round(FullAt / 5.0) * 5; return Math.Max(80, Math.Min(100, v)); } }
        public bool NotifyAll { get; set; }      // master switch for all notifications
        public bool UseGHub { get; set; }
        public bool UseRazer { get; set; }
        public bool UseDualSense { get; set; }
        public bool UseHid { get; set; }             // standard HID battery of USB receivers
        public bool UseXbox { get; set; }            // Xbox controllers through XInput
        public bool UseHeadsetControl { get; set; }  // headsets through HeadsetControl, when it is installed
        public bool CheckUpdates { get; set; }       // ask GitHub for a new release twice a day
        public long LastUpdateCheck { get; set; }    // UTC ticks
        public string UpdateNotified { get; set; }   // the version the "update available" notification was shown for
        public string Language { get; set; }     // "" — system language
        public Dictionary<string, DeviceSettings> Devices { get; set; }
        // Devices removed from the list. G HUB, Synapse and Bluetooth keep listing a device that is off, so without
        // this it would be back as "not connected" within a minute; it comes back only when it really connects.
        public List<string> Forgotten { get; set; }

        public AppSettings()
        {
            SettingsVersion = 0; // files from older versions lack this field — it stays 0
            Autostart = true;
            Notify = true;
            HideDisconnected = true;
            DualSenseExtended = true;
            UseWindowsBluetooth = true;
            DefaultStyle = "combo";
            DisplayMode = "panel";
            PanelShowBar = true;
            PanelOffset = 0;
            PanelSize = "normal";
            PanelBar = "bar";
            PanelNumberColor = "level";
            PanelPercentSign = true;
            PanelAnimate = true;
            Accent = "";
            DefaultIconPack = "material";
            NotifyCritical = true;
            NotifyFull = true;
            FullAt = 100;
            ToastStay = "back";
            HoldInGames = true;
            NotifyAll = true;
            UseGHub = true;
            UseRazer = true;
            UseDualSense = true;
            UseHid = true;
            UseXbox = true;
            UseHeadsetControl = true;
            CheckUpdates = true;
            Language = "";
            Devices = new Dictionary<string, DeviceSettings>();
            Forgotten = new List<string>();
        }

        static string FilePath { get { return Path.Combine(Log.Dir, "settings.json"); } }

        public static AppSettings Load()
        {
            try
            {
                var s = SafeFile.Read(FilePath, t => new JavaScriptSerializer().Deserialize<AppSettings>(t), "Settings");
                {
                    if (s != null)
                    {
                        if (s.Devices == null) s.Devices = new Dictionary<string, DeviceSettings>();
                        if (s.Forgotten == null) s.Forgotten = new List<string>();
                        if (s.SettingsVersion < 2)
                        {
                            // version 2: new default icon style — "icon + percent"
                            s.DefaultStyle = "combo";
                            foreach (var d in s.Devices.Values) if (d != null && d.Style == "ring") d.Style = "";
                            s.SettingsVersion = 2;
                            s.Save();
                        }
                        if (string.IsNullOrEmpty(s.DefaultStyle)) s.DefaultStyle = "combo";
                        if (!s.PanelShowBar) { s.PanelBar = "none"; s.PanelShowBar = true; }
                        if (string.IsNullOrEmpty(s.PanelSize)) s.PanelSize = "normal";
                        if (string.IsNullOrEmpty(s.PanelBar)) s.PanelBar = "bar";
                        if (string.IsNullOrEmpty(s.PanelNumberColor)) s.PanelNumberColor = "level";
                        if (string.IsNullOrEmpty(s.PanelNumberCustom) && s.PanelNumberColor.StartsWith("#")) s.PanelNumberCustom = s.PanelNumberColor;
                        if (string.IsNullOrEmpty(s.DefaultIconPack)) s.DefaultIconPack = "material";
                        if (s.Language == null) s.Language = "";
                        if (s.ToastStay == "short") s.ToastStay = "7";
                        if (Array.IndexOf(new[] { "3", "5", "7", "10", "15", "30", "back", "close" }, s.ToastStay) < 0) s.ToastStay = "back";
                        if (s.SettingsVersion < 4)
                        {
                            // version 4: one icon gallery instead of a tab per icon set
                            foreach (var d in s.Devices.Values)
                            {
                                if (d == null) continue;
                                if (string.IsNullOrEmpty(d.LastIcon)) d.LastIcon = d.LastLucide ?? d.LastTabler ?? d.LastFluent;
                                d.LastLucide = d.LastTabler = d.LastFluent = null;
                            }
                            s.SettingsVersion = 4;
                            s.Save();
                        }
                        return s;
                    }
                }
            }
            catch (Exception ex) { Log.Write("Settings load: " + ex.Message); }
            var fresh = new AppSettings();
            fresh.SettingsVersion = 4;
            return fresh;
        }

        public void Save()
        {
            try
            {
                SafeFile.Write(FilePath, new JavaScriptSerializer().Serialize(this));
            }
            catch (Exception ex) { Log.Write("Settings save: " + ex.Message); }
        }

        // Device settings without creating an entry (for samples in the preview).
        public DeviceSettings Peek(string key)
        {
            DeviceSettings d;
            return key != null && Devices.TryGetValue(key, out d) && d != null ? d : new DeviceSettings();
        }

        public DeviceSettings For(string key)
        {
            DeviceSettings d;
            if (!Devices.TryGetValue(key, out d) || d == null)
            {
                d = new DeviceSettings();
                Devices[key] = d;
            }
            return d;
        }
    }
}
