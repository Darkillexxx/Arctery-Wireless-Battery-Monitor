using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Arctery
{
    // ------------------------------------------------------------------ tray

    class TrayEntry
    {
        public NotifyIcon Icon;
        public string RenderKey;
        public IntPtr HIcon;
    }

    partial class TrayApp : ApplicationContext
    {
        public static AppSettings Settings;
        public static TrayApp Instance;
        public static bool TestMode; // UI self-test: changes are not saved and affect nothing
        readonly Dictionary<string, TrayEntry> entries = new Dictionary<string, TrayEntry>();
        readonly System.Windows.Forms.Timer timer;
        readonly System.Windows.Forms.Timer animTimer;
        readonly System.Windows.Forms.Timer clickTimer;
        readonly System.Windows.Forms.Timer frontTimer;
        readonly NotifyIcon mainIcon;
        readonly DateTime started = DateTime.Now;
        readonly TaskbarPanel panel;
        readonly HashSet<string> notified = LoadNotified();      // "low|key", "crit|key", "full|key"
        // warnings waiting until the user can see them (PC locked, full-screen game): id → the card
        class HeldWarning { public string Key, Title, Text, Icon; public Color Tint; public bool Sound; }
        readonly Dictionary<string, HeldWarning> heldBack = new Dictionary<string, HeldWarning>();
        readonly Dictionary<string, bool> wasCharging = new Dictionary<string, bool>();
        Dashboard dashboard;
        Flyout flyout;
        DateTime flyoutClosedAt = DateTime.MinValue;
        public List<DeviceState> LastSnapshot = new List<DeviceState>();
        int forgottenSeen;
        int heldTick;
        int lastStoreVersion = -1, lastThemeVersion = -1, lastIconSize = -1;
        long resyncAt; // UTC ticks of a forced Sync after sleep (0: none), set from the power event, see its handler
        volatile bool themeDirty;
        DateTime nextTrim = DateTime.UtcNow.AddSeconds(40);
        DateTime mainIconUntil = DateTime.MinValue;
        int tickCount, snapTick;
        bool warmedUp;
        readonly Stopwatch animClock = Stopwatch.StartNew();
        static Color? winAccent;

        [DllImport("kernel32.dll")]
        static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

        public TrayApp()
        {
            Instance = this;
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            Settings = AppSettings.Load();
            L.Apply(Settings.Language);
            Autostart.Apply(Settings.Autostart);
            History.Load();
            // Razer devices once kept under a placeholder serial ("razer:NOSERIALNUMBER") were a second copy of a
            // device that is also listed with its real serial: they are removed (4.3.2)
            foreach (var k in Settings.Devices.Keys.Where(k => k.StartsWith("razer:") && RazerProvider.Sn(k.Substring(6)) == null).ToList())
            {
                Settings.Devices.Remove(k);
                History.Forget(k);
            }
            Store.SetForgotten(Settings.Forgotten); // before the sources start: removed devices that are off stay away
            forgottenSeen = Store.ForgottenVersion;
            Log.Write("Start, version " + Program.Version);
            panel = new TaskbarPanel(this);

            new GHubProvider().Start();
            new RazerProvider().Start();
            new DualSenseProvider().Start();
            new WinBtProvider().Start();
            new XboxProvider().Start();
            new HidBatteryProvider().Start();
            new HeadsetControlProvider().Start();
            Poller.Start();

            // Theme and resume from sleep come from Windows events, no constant polling.
            SystemEvents.UserPreferenceChanged += (s, e) => themeDirty = true;
            SystemEvents.PowerModeChanged += (s, e) =>
            {
                if (e.Mode == PowerModes.Resume)
                {
                    // A device that still reports the same level does not change the Store, so nothing would record
                    // it as connected again after the sleep marker: one Sync once the sources have answered does.
                    History.Woke();
                    Poller.RunAllNow();
                    System.Threading.Interlocked.Exchange(ref resyncAt, DateTime.UtcNow.AddSeconds(6).Ticks);
                }
                else if (e.Mode == PowerModes.Suspend)
                {
                    MarkAsleep();
                    // only matters if the PC did not really sleep, see History.Asleep
                    System.Threading.Interlocked.Exchange(ref resyncAt, DateTime.UtcNow.AddSeconds(65).Ticks);
                }
            };
            // shutdown or sign-out: keep the last minutes of history
            SystemEvents.SessionEnding += (s, e) => { Log.Write("Windows is ending the session: " + e.Reason); History.Save(true); };

            mainIcon = new NotifyIcon();
            mainIcon.Text = L.T("tray.searching");
            mainIcon.Icon = AppIcon(SystemInformation.SmallIconSize.Width);
            mainIcon.ContextMenuStrip = BuildMenu(null);
            mainIcon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleFlyout(); };
            mainIcon.DoubleClick += (s, e) => OpenSettings(null);
            mainIcon.Visible = true;

            // The timer only compares the change counter; redraw happens only when something changed.
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 1000;
            timer.Tick += (s, e) => Tick();
            timer.Start();

            // Charging animation: ~15 fps and only while something is charging.
            animTimer = new System.Windows.Forms.Timer();
            animTimer.Interval = 83;
            animTimer.Tick += (s, e) => AnimTick();

            // a click on the bar opens the quick overview once the taskbar has finished handling the click
            clickTimer = new System.Windows.Forms.Timer();
            clickTimer.Interval = 15; // no double-click wait: just let the taskbar finish handling the click
            clickTimer.Tick += (s, e) => { clickTimer.Stop(); ToggleFlyout(); };

            // A second launch of Arctery, or a start by the user (not at sign-in): show the window,
            // so it is clear the app runs even with no devices yet.
            var ui = System.Threading.SynchronizationContext.Current;
            try
            {
                var ev = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, Program.ShowEventName);
                var t = new System.Threading.Thread(() =>
                {
                    while (true) { ev.WaitOne(); if (ui != null) ui.Post(_ => OpenSettings(null), null); }
                });
                t.IsBackground = true;
                t.Name = "Show";
                t.Start();
            }
            catch (Exception ex) { Log.Write("Show event: " + ex.Message); }
            uiContext = ui;
            if (!TestMode)
            {
                Updater.Start();
                // the tray menu builds its items, the update item too, each time it opens: no rebuild here
                Updater.Changed += () => { if (ui != null) ui.Post(_ => OfferUpdate(), null); };
            }
            if (Program.JustUpdated)
            {
                var told = new System.Windows.Forms.Timer();
                told.Interval = 2500;
                told.Tick += (s, e) => { told.Stop(); told.Dispose(); Notify(L.F("upd.done", Program.Version), L.T("upd.done.desc"), "lucide:download", Theme.Accent, false); };
                told.Start();
            }
            if (!Program.Autostarted && !TestMode)
            {
                var once = new System.Windows.Forms.Timer();
                once.Interval = 1500; // the sources have had a moment to find the devices
                once.Tick += (s, e) => { once.Stop(); once.Dispose(); OpenSettings(null); };
                once.Start();
            }

            frontTimer = new System.Windows.Forms.Timer();
            frontTimer.Interval = 120;
            frontTimer.Tick += (s, e) =>
            {
                frontTimer.Stop();
                if (dashboard != null && !dashboard.IsDisposed && dashboard.Visible) Native.ForceForeground(dashboard);
            };
        }

        public void PanelClicked()
        {
            clickTimer.Stop();
            clickTimer.Start();
        }

        public void PanelDoubleClicked(string key)
        {
            clickTimer.Stop();
            OpenSettings(key);
        }

        static void ReportError(string what, Exception ex)
        {
            Log.Write(what + ": " + ex);
            try
            {
                MessageBox.Show(what + ":\n\n" + ex.Message + "\n\n" + L.T("err.details"),
                                "Arctery", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }

        // ---------- appearance

        public static Color AccentColor()
        {
            var a = Settings != null ? Settings.Accent : null;
            if (!string.IsNullOrEmpty(a))
            {
                Color c;
                if (TryParseHex(a, out c)) return c;
            }
            return WindowsAccentColor();
        }

        // The Windows accent color itself — whatever the app's own accent is set to.
        public static Color WindowsAccentColor()
        {
            if (winAccent == null)
            {
                Color c = Color.FromArgb(0x4C, 0x8D, 0xFF);
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                    {
                        var v = k == null ? null : k.GetValue("AccentColor");
                        if (v is int)
                        {
                            int abgr = (int)v;
                            c = Color.FromArgb(abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF);
                            // a very dark accent is hard to read on a dark background — lighten it
                            if (c.GetBrightness() < 0.35f) c = PanelRenderer.Mix(c, Color.White, 0.35f);
                        }
                    }
                }
                catch { }
                winAccent = c;
            }
            return winAccent.Value;
        }

        public static bool TryParseHex(string s, out Color c)
        {
            c = Color.Empty;
            if (string.IsNullOrEmpty(s)) return false;
            s = s.Trim().TrimStart('#');
            int v;
            if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromArgb((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
            return true;
        }

        public static Color IconColorFor(DeviceSettings ds, int pct, bool connected, bool light)
        {
            Color fg = light ? Color.FromArgb(20, 20, 20) : Color.White;
            Color c = fg;
            string mode = ds == null ? "" : (ds.IconColor ?? "");
            if (mode == "accent") c = AccentColor();
            else if (mode == "level") c = Render.LevelColor(connected ? pct : -1, Settings.LowThreshold, light);
            else
            {
                Color hex;
                if (TryParseHex(mode, out hex)) c = hex;
            }
            return connected ? c : Color.FromArgb(140, c);
        }

        public static Icon AppIcon(int size)
        {
            return Logo.AsIcon(size);
        }

        public string DisplayName(DeviceState d)
        {
            var ds = Settings.Peek(d.Key);
            return string.IsNullOrEmpty(ds.CustomName) ? BaseName(d.Name, d.Kind) : ds.CustomName;
        }

        // Short name for tooltips: the user's own name (if set), otherwise the device type.
        public static string ShortName(DeviceState d)
        {
            var ds = Settings.Peek(d.Key);
            if (!string.IsNullOrEmpty(ds.CustomName)) return ds.CustomName;
            return KindName(d.Kind);
        }

        // The name a device reports; a receiver without a product string has none, then the localized type.
        // "Wireless device" is the English stand-in that older versions saved for such receivers.
        public static string BaseName(string name, DevKind kind)
        {
            return string.IsNullOrEmpty(name) || name == "Wireless device" ? KindName(kind) : name;
        }

        public static string KindName(DevKind kind)
        {
            switch (kind)
            {
                case DevKind.Mouse: return L.T("sample.mouse");
                case DevKind.Keyboard: return L.T("sample.keyboard");
                case DevKind.Headset: return L.T("sample.headset");
                case DevKind.Gamepad: return L.T("sample.pad");
                case DevKind.Speaker: return L.T("kind.speaker");
                default: return L.T("kind.unknown");
            }
        }

        public static string IconFor(DeviceSettings ds, DevKind kind, bool tiny = false)
        {
            string id = IconForCore(ds, kind);
            return tiny ? IconLib.Tiny(id, kind) : id;
        }

        static string IconForCore(DeviceSettings ds, DevKind kind)
        {
            string id = ds.IconId;
            if (!string.IsNullOrEmpty(id))
            {
                if (id == "custom") { if (!string.IsNullOrEmpty(ds.CustomImage)) return "custom"; }
                else if (id == "text") { if (!string.IsNullOrEmpty((ds.CustomText ?? "").Trim())) return "text"; }
                // an icon this build does not have (a backup from a newer version): the default for the kind
                else if (!IconLib.IsVector(id) || IconLib.Exists(id)) return id;
            }
            else
            {
                // settings of versions 1–3
                if (ds.Icon == "custom" && !string.IsNullOrEmpty(ds.CustomImage)) return "custom";
                if (ds.Icon == "text" && !string.IsNullOrEmpty((ds.CustomText ?? "").Trim())) return "text";
                if (!string.IsNullOrEmpty(ds.Icon) && ds.Icon != "auto" && ds.Icon != "custom" && ds.Icon != "text") return "fluent:" + ds.Icon;
            }
            return IconLib.ForKind(Settings.DefaultIconPack, kind);
        }

        public static string StyleFor(DeviceSettings ds)
        {
            return string.IsNullOrEmpty(ds.Style) ? Settings.DefaultStyle : ds.Style;
        }

        // ---------- menu, windows

        public ContextMenuStrip CreateMenu(string key) { return BuildMenu(key); }

        ContextMenuStrip BuildMenu(string key)
        {
            var m = new ContextMenuStrip();
            m.Renderer = new DarkMenuRenderer();
            m.Opening += (s, e) =>
            {
                m.Items.Clear();
                foreach (var d in LastSnapshot.OrderBy(x => x.Key))
                {
                    if (!d.Connected) continue;
                    var it = new ToolStripMenuItem(DisplayName(d) + L.Comma + (d.Percent >= 0 ? d.Percent + "%" : L.T("st.nodata")) + (d.Charging ? " ⚡" : ""));
                    string k = d.Key;
                    it.Click += (s2, e2) => OpenSettings(k);
                    if (k == key) it.Font = new Font(it.Font, FontStyle.Bold);
                    m.Items.Add(it);
                }
                if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
                if (Updater.Latest != null && !Updater.Installing)
                {
                    var up = new ToolStripMenuItem(L.F("tray.update", Updater.Latest));
                    up.Font = new Font(up.Font, FontStyle.Bold);
                    up.Click += (s2, e2) => Updater.Install(err => UpdateFailedFromAnyThread());
                    m.Items.Add(up);
                    m.Items.Add(new ToolStripSeparator());
                }
                var fly = new ToolStripMenuItem(L.T("menu.show"));
                fly.Click += (s2, e2) => ToggleFlyout();
                m.Items.Add(fly);
                var settings = new ToolStripMenuItem(L.T("menu.settings"));
                settings.Click += (s2, e2) => OpenSettings(key);
                m.Items.Add(settings);
                var auto = new ToolStripMenuItem(L.T("gen.autostart"));
                auto.Checked = Settings.Autostart;
                auto.Click += (s2, e2) =>
                {
                    Settings.Autostart = !Settings.Autostart;
                    Autostart.Apply(Settings.Autostart);
                    Settings.Save();
                };
                m.Items.Add(auto);
                m.Items.Add(new ToolStripSeparator());
                var exit = new ToolStripMenuItem(L.T("menu.exit"));
                exit.Click += (s2, e2) => { Log.Write("Exit: chosen in the tray menu"); ExitAll(); };
                m.Items.Add(exit);
                e.Cancel = false;
            };
            m.Items.Add("…");
            return m;
        }

        public void OpenSettings(string key)
        {
            try { OpenSettingsCore(key); }
            catch (Exception ex) { ReportError(L.T("err.settings"), ex); }
        }

        void OpenSettingsCore(string key)
        {
            CloseFlyout();
            if (dashboard == null || dashboard.IsDisposed)
            {
                dashboard = new Dashboard(this);
                dashboard.FormClosed += (s, e) =>
                {
                    dashboard = null;
                    nextTrim = DateTime.UtcNow.AddSeconds(5); // window closed — give the memory back to the system
                };
            }
            if (!dashboard.Visible) dashboard.Show();
            if (dashboard.WindowState == FormWindowState.Minimized) dashboard.WindowState = FormWindowState.Normal;
            Native.ForceForeground(dashboard);
            if (key != null) dashboard.SelectDevice(key);
            // the taskbar takes focus back after the click — bring the window to the front again a bit later
            frontTimer.Stop();
            frontTimer.Start();
        }

        public void ToggleFlyout()
        {
            try { ToggleFlyoutCore(); }
            catch (Exception ex) { ReportError(L.T("err.flyout"), ex); }
        }

        void ToggleFlyoutCore()
        {
            if (flyout != null && !flyout.IsDisposed) { CloseFlyout(); return; }
            // a click on the bar right after the window closed (focus loss) — do not reopen
            if ((DateTime.Now - flyoutClosedAt).TotalMilliseconds < 250) return;
            flyout = new Flyout(this, panel.HasItems ? panel.ScreenBounds : Rectangle.Empty);
            flyout.FormClosed += (s, e) =>
            {
                flyout = null;
                flyoutClosedAt = DateTime.Now;
                nextTrim = DateTime.UtcNow.AddSeconds(5);
            };
            flyout.Show();
            flyout.Activate();
        }

        void CloseFlyout()
        {
            if (flyout != null && !flyout.IsDisposed) flyout.Close();
            flyout = null;
        }

        // A data source was turned on or off.
        public void SourcesChanged()
        {
            Store.Purge();
            Poller.RunAllNow();
        }

        // The language changed: recreate windows with the new labels.
        public void LanguageChanged(string page)
        {
            L.Apply(Settings.Language);
            var oldMenu = mainIcon.ContextMenuStrip;
            mainIcon.ContextMenuStrip = BuildMenu(null);
            if (oldMenu != null) oldMenu.Dispose();   // an opened strip keeps its window until disposed
            if (dashboard != null && !dashboard.IsDisposed) dashboard.Relocalize(page);
            lastStoreVersion = -1;
        }

        // Each kind of notification has its own color and icon: low — amber, critical — red, fully charged — green.
        internal static readonly Color LowTint = Color.FromArgb(0xFF, 0xB0, 0x20);
        internal static readonly Color CritTint = Color.FromArgb(0xFF, 0x5A, 0x5F);
        internal static Color FullTint { get { return Render.ChargeColor(false); } }

        // "Show example": all three kinds, one after another, the way they really look
        public void TestNotification()
        {
            if (TestMode) return;
            var examples = new Action[]
            {
                () => Notify(L.T("notify.low"), L.F("n.low.left", L.T("sample.mouse"), 18, History.Format(3)), "phosphorf:battery-low", LowTint, false),
                () => Notify(L.T("notify.crit"), L.F("n.crit.text", L.T("sample.headset"), 4), "phosphorf:battery-warning", CritTint, false),
                () => Notify(FullTitle(), L.F("n.full.text", L.T("sample.keyboard"), Settings.ChargeTarget), "phosphorf:battery-full", FullTint, false),
            };
            int i = 0;
            var t = new System.Windows.Forms.Timer { Interval = 350 };
            t.Tick += (s, e) =>
            {
                examples[i++]();
                if (i >= examples.Length) { t.Stop(); t.Dispose(); }
            };
            examples[i++]();
            t.Start();
        }

        // ---------- timers

        void Tick()
        {
            Store.CommitPending();
            if (themeDirty)
            {
                themeDirty = false;
                // Windows sends this for many reasons (wallpaper, lock, other apps' settings): redraw only when the
                // taskbar theme or the accent color really changed
                Color oldAccent = WindowsAccentColor();
                winAccent = null;
                Render.ThemeChanged();
                if (WindowsAccentColor() != oldAccent) Render.ThemeVersion++;
            }
            int size = SystemInformation.SmallIconSize.Width;
            bool searching = (DateTime.Now - started).TotalSeconds < 25;
            bool notifyExpired = mainIconUntil != DateTime.MinValue && DateTime.Now > mainIconUntil;
            if (notifyExpired) mainIconUntil = DateTime.MinValue;
            bool held = heldBack.Count > 0 && ++heldTick % 3 == 0 && !NobodySees(); // a held warning can be shown now
            long due = System.Threading.Interlocked.Read(ref resyncAt);
            // while History still pauses recording (a missed Resume) a Sync would be dropped: wait until it records again
            if (due != 0 && DateTime.UtcNow.Ticks >= due && !History.Paused)
            {
                System.Threading.Interlocked.CompareExchange(ref resyncAt, 0, due);
                lastStoreVersion = -1;
            }
            if (Store.Version != lastStoreVersion || Render.ThemeVersion != lastThemeVersion || size != lastIconSize || searching || notifyExpired || held)
                Sync();
            else if (++tickCount % 2 == 0)
                panel.CheckPosition(); // the taskbar may have changed size or Explorer restarted
            UpdateAnimTimer();

            History.Save(false);
            if (++snapTick % 3 == 0) { CheckSnapshotRequest(); CheckSelfTestRequest(); }
            if (!warmedUp && (DateTime.Now - started).TotalSeconds > 6) Warmup();

            if (DateTime.UtcNow >= nextTrim)
            {
                // give unused memory back to Windows: when idle the app uses minimal RAM
                nextTrim = DateTime.UtcNow.AddMinutes(10);
                try
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, new IntPtr(-1), new IntPtr(-1));
                }
                catch { }
            }
        }

        // Once after start, warm up the quick-overview window in advance (JIT, fonts),
        // so the first click on the bar does not freeze the taskbar.
        void Warmup()
        {
            warmedUp = true;
            try
            {
                using (var f = new Flyout(this, Rectangle.Empty))
                using (var bmp = new Bitmap(Math.Max(1, f.Width), Math.Max(1, f.Height)))
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                // and the settings window — so the first open is instant
                using (var d = new Dashboard(this))
                using (var bmp = new Bitmap(Math.Max(1, d.Width), Math.Max(1, d.Height)))
                    d.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                Theme.UiFont(10f, false);
                Theme.DisplayFont(14f, true);
            }
            catch (Exception ex) { Log.Write("Warmup: " + ex.Message); }
            nextTrim = DateTime.UtcNow.AddSeconds(3);
        }

        public static float AnimPhase
        {
            get { return Instance == null ? 0 : (float)((Instance.animClock.ElapsedMilliseconds % 2600) / 2600.0); }
        }

        // The charging animation runs only while it means something: it pauses when nobody sees the screen
        // (locked, full-screen game) and stops when no charge level has moved for 10 minutes — a mouse that lives
        // on a charging pad reports "charging" all day.
        string chargeSig = "";
        DateTime chargeMoved = DateTime.UtcNow;

        void UpdateAnimTimer()
        {
            string sig = string.Join(",", LastSnapshot.Where(d => d.Connected && d.Charging).Select(d => d.Key + ":" + d.Percent).ToArray());
            if (sig != chargeSig) { chargeSig = sig; chargeMoved = DateTime.UtcNow; }
            bool need = Settings.PanelAnimate && Settings.DisplayMode != "tray" && panel.AnyCharging &&
                        (DateTime.UtcNow - chargeMoved).TotalMinutes < 10 && !Toast.UserBusy();
            if (need && !animTimer.Enabled) animTimer.Start();
            else if (!need && animTimer.Enabled)
            {
                animTimer.Stop();
                panel.Animate(0);
            }
        }

        void AnimTick()
        {
            panel.Animate(AnimPhase);
        }

        System.Threading.SynchronizationContext uiContext;

        // the updater has started the new copy: this one closes the same way "Exit" does
        public void QuitFromAnyThread()
        {
            if (uiContext != null) uiContext.Post(_ => ExitAll(), null);
            else ExitAll();
        }

        void ExitAll()
        {
            timer.Stop();
            animTimer.Stop();
            History.MarkStopped();
            History.Save(true);
            foreach (var e in entries.Values)
            {
                e.Icon.Visible = false;
                e.Icon.Dispose();
                if (e.HIcon != IntPtr.Zero) Native.DestroyIcon(e.HIcon);
            }
            mainIcon.Visible = false;
            mainIcon.Dispose();
            panel.Destroy();
            CloseFlyout();
            if (dashboard != null && !dashboard.IsDisposed) dashboard.Close();
            ExitThread();
        }

        // The PC goes to sleep: the chart should show a gap for the night, not the level from before the sleep.
        static void MarkAsleep()
        {
            try
            {
                History.Asleep();
                foreach (var d in Store.Snapshot())
                {
                    if (!d.Connected) continue;
                    d.Connected = false;
                    History.Record(d);
                }
                History.Save(true);
            }
            catch (Exception ex) { Log.Write("Sleep: " + ex.Message); }
        }

        // ---------- notifications

        // Our own notification card: Windows balloon tips get silently dropped
        // (Do Not Disturb, notification settings, a freshly created tray icon).
        // A new version: one notification per version, clicking it opens About with the Update button.
        // Not while something runs full screen; the next check (or the next start) offers it again.
        void OfferUpdate()
        {
            string v = Updater.Latest;
            if (v == null || Updater.Installing || v == Settings.UpdateNotified || NobodySees()) return;
            Settings.UpdateNotified = v;
            Settings.Save();
            try
            {
                var t = Toast.Show(L.F("upd.available", v), L.T("upd.toast.desc"), "lucide:download", Theme.Accent, false);
                t.Clicked = () => { OpenSettings(null); if (dashboard != null && !dashboard.IsDisposed) dashboard.ShowPageFor("about"); };
            }
            catch (Exception ex) { Log.Write("Toast: " + ex.Message); }
        }

        // could not update in place (no write access, download failed): the release page has the zip
        public void UpdateFailed()
        {
            Notify(L.T("upd.failed"), L.T("upd.failed.desc"), "lucide:download", Theme.Accent, false);
            try { Process.Start(Updater.ReleasesPage); } catch { }
        }

        // from the updater's thread: through the app's own context, which outlives the settings window that
        // may have started the update and been closed since
        public void UpdateFailedFromAnyThread()
        {
            if (uiContext != null) uiContext.Post(_ => UpdateFailed(), null);
        }

        bool Notify(string title, string text, string iconId, Color tint, bool sound)
        {
            try { Toast.Show(title, text, iconId, tint, sound); return true; }
            catch (Exception ex) { Log.Write("Toast: " + ex.Message); return false; }
        }

        // How often: every warning is shown once per discharge.
        //   low      — when the charge drops to the threshold; again only after it has been above threshold + 5 %;
        //   critical — at the critical level (2–20 %, 5 by default); again only after it has been 5 % above it;
        //   full     — at the charge limit (80–100 %, 100 by default) on the charger; again only after it has
        //              dropped 5 % below the limit.
        // Plugging in for a minute, a device that drops off and comes back, a flickering "charging" flag —
        // none of these repeat a warning. What was shown is kept in notified.txt, so restarting Arctery
        // or the PC does not repeat it either. While the PC is locked or a full-screen game runs, the warning waits
        // and is shown after; a card shown while the user is away stays on screen until they are back.
        static string NotifiedPath { get { return System.IO.Path.Combine(Log.Dir, "notified.txt"); } }

        static HashSet<string> LoadNotified()
        {
            var set = SafeFile.Read(NotifiedPath, t => new HashSet<string>(t.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#"))), "Notifications")
                      ?? new HashSet<string>();
            return set;
        }

        void SaveNotified()
        {
            try { SafeFile.Write(NotifiedPath, "# warnings already shown: kind|device\r\n" + string.Join("\r\n", notified.OrderBy(x => x).ToArray()) + "\r\n"); }
            catch (Exception ex) { Log.Write("notified.txt: " + ex.Message); }
        }

        bool Was(string kind, string key) { return notified.Contains(kind + "|" + key); }

        void Rearm(string kind, string key)
        {
            if (notified.Remove(kind + "|" + key)) SaveNotified();
            heldBack.Remove(kind + "|" + key);
        }

        // A card now would go unseen: the PC is locked — or a full-screen game runs and the user asked to wait then.
        static bool NobodySees() { return Toast.Locked() || (Settings.HoldInGames && Toast.FullScreen()); }

        // Shows the warning, or holds it back while nobody can see it. True — it was shown.
        bool Warn(string kind, string key, string title, string text, string icon, Color tint, bool sound)
        {
            string id = kind + "|" + key;
            if (NobodySees())
            {
                if (!heldBack.ContainsKey(id)) Log.Write("Notification held until the user can see it: " + title);
                heldBack[id] = new HeldWarning { Key = key, Title = title, Text = text, Icon = icon, Tint = tint, Sound = sound };
                return false;
            }
            heldBack.Remove(id);
            if (!Notify(title, text, icon, tint, sound)) return false; // not shown — tried again on the next update
            notified.Add(id);
            SaveNotified();
            return true;
        }

        // The user can see cards again: show what waited, if it still holds — "charged" too, even if the device
        // was unplugged during the game.
        void ShowHeld(List<DeviceState> snap)
        {
            if (heldBack.Count == 0 || NobodySees()) return;
            foreach (var kv in heldBack.ToList())
            {
                heldBack.Remove(kv.Key);
                string kind = kv.Key.Substring(0, kv.Key.IndexOf('|'));
                var d = snap.FirstOrDefault(x => x.Key == kv.Value.Key);
                bool still = d != null && d.Percent >= 0 && Settings.NotifyAll && (
                    kind == "low" ? Settings.Notify && !d.Charging && d.Percent <= Settings.LowThreshold :
                    kind == "crit" ? Settings.NotifyCritical && !d.Charging && d.Percent <= Settings.CritLevel :
                    Settings.NotifyFull && d.Percent >= Settings.ChargeTarget - 5);
                if (!still || notified.Contains(kv.Key)) continue;
                if (Notify(kv.Value.Title, kv.Value.Text, kv.Value.Icon, kv.Value.Tint, kv.Value.Sound))
                {
                    notified.Add(kv.Key);
                    if (kind == "crit") notified.Add("low|" + kv.Value.Key);
                    SaveNotified();
                }
            }
        }

        // In a notification: the user's own name; otherwise the device type ("Mouse"), or the full device name when
        // the type says nothing or there are two devices of that type.
        static string NotifyName(DeviceState d, List<DeviceState> snap)
        {
            var ds = Settings.Peek(d.Key);
            if (!string.IsNullOrEmpty(ds.CustomName)) return ds.CustomName;
            bool twin = snap.Any(x => x.Key != d.Key && x.Kind == d.Kind);
            if (d.Kind == DevKind.Other || twin) return BaseName(d.Name, d.Kind);
            return ShortName(d);
        }

        void CheckNotifications(DeviceState d, string name)
        {
            bool prevCharging;
            wasCharging.TryGetValue(d.Key, out prevCharging);
            if (d.Connected && d.Percent >= 0) wasCharging[d.Key] = d.Charging;
            if (!d.Connected || d.Percent < 0) return;
            bool on = Settings.NotifyAll && !TestMode;
            string k = d.Key;

            // re-arm only on a real change of charge, not on the "charging" flag
            if (d.Percent > Settings.LowThreshold + 5) Rearm("low", k);
            int crit = Settings.CritLevel;
            if (d.Percent > crit + 5) Rearm("crit", k);
            int target = Settings.ChargeTarget;
            if (d.Percent < target - 5) Rearm("full", k);

            if (!d.Charging && d.Percent <= crit && on && Settings.NotifyCritical)
            {
                if (!Was("crit", k) && Warn("crit", k, L.T("notify.crit"), L.F("n.crit.text", name, d.Percent), "phosphorf:battery-warning", CritTint, true))
                {
                    // the low warning would say less — do not show it after this one
                    notified.Add("low|" + k);
                    SaveNotified();
                }
                if (heldBack.ContainsKey("crit|" + k)) heldBack.Remove("low|" + k);
            }
            else if (!d.Charging && d.Percent <= Settings.LowThreshold && on && Settings.Notify)
            {
                if (!Was("low", k))
                {
                    string est = History.Estimate(d);
                    Warn("low", k, L.T("notify.low"), est != null ? L.F("n.low.left", name, d.Percent, est) : L.F("n.low.text", name, d.Percent), "phosphorf:battery-low", LowTint, true);
                }
            }

            if (d.Percent >= target && (d.Charging || prevCharging) && on && Settings.NotifyFull && !Was("full", k))
                Warn("full", k, FullTitle(), L.F("n.full.text", name, d.Percent), "phosphorf:battery-full", FullTint, false);
        }

        // "Fully charged" at 100 %, "Charged to 85%" for a lower limit
        internal static string FullTitle()
        {
            int t = Settings.ChargeTarget;
            return t >= 100 ? L.T("notify.full") : L.F("notify.target", t);
        }

        // ---------- sync

        internal static int KindOrder(DevKind k)
        {
            switch (k)
            {
                case DevKind.Mouse: return 0;
                case DevKind.Keyboard: return 1;
                case DevKind.Headset: return 2;
                case DevKind.Gamepad: return 3;
                case DevKind.Speaker: return 4;
                default: return 5;
            }
        }

        public List<DeviceState> ShownDevices(List<DeviceState> snap)
        {
            var shown = new List<DeviceState>();
            foreach (var d in snap)
            {
                var ds = Settings.For(d.Key);
                if (!ds.Hidden && (d.Connected || !Settings.HideDisconnected)) shown.Add(d);
            }
            return shown.OrderBy(d => KindOrder(d.Kind)).ThenBy(d => DisplayName(d)).ToList();
        }

        public void Sync()
        {
            lastStoreVersion = Store.Version;
            lastThemeVersion = Render.ThemeVersion;
            var snap = Store.Snapshot().OrderBy(d => d.Key).ToList();
            LastSnapshot = snap;
            bool light = Render.LightTaskbar();
            int size = SystemInformation.SmallIconSize.Width;
            lastIconSize = size;
            bool dirty = false;
            // a removed device connected again (or one was removed): keep the list in the settings file
            int fv = Store.ForgottenVersion;
            if (fv != forgottenSeen)
            {
                forgottenSeen = fv;
                Settings.Forgotten = Store.Forgotten();
                dirty = !TestMode;
            }

            foreach (var d in snap)
            {
                // a DualSense first seen by its serial: it takes over the settings and history of the old key
                int colon = d.Key.StartsWith("dualsense") ? d.Key.IndexOf(':') : -1;
                if (colon > 0 && !Settings.Devices.ContainsKey(d.Key) && Settings.Devices.ContainsKey(d.Key.Substring(0, colon)))
                {
                    string old = d.Key.Substring(0, colon);
                    Settings.Devices[d.Key] = Settings.Devices[old];
                    Settings.Devices.Remove(old);
                    History.Rename(old, d.Key);
                    dirty = true;
                }
                var ds = Settings.For(d.Key);
                if (ds.LastName != d.Name || ds.Source != d.Source || ds.Kind != d.Kind.ToString())
                {
                    ds.LastName = d.Name;
                    ds.Source = d.Source;
                    ds.Kind = d.Kind.ToString();
                    dirty = true;
                }
                History.Record(d);
            }
            var shown = ShownDevices(snap);

            // the wide bar on the taskbar
            bool panelOk = false;
            if (Settings.DisplayMode != "tray")
            {
                try { panelOk = panel.Redraw(shown); }
                catch (Exception ex) { Log.Write("Panel: " + ex.Message); }
            }
            else panel.Redraw(new List<DeviceState>());
            // if the bar could not be embedded (e.g. vertical taskbar) — show tray icons
            bool useTray = Settings.DisplayMode != "panel" || !panelOk;

            int visible = panelOk && shown.Count > 0 ? 1 : 0;
            var shownKeys = new HashSet<string>(shown.Select(d => d.Key));
            foreach (var kv in entries)
                if ((!useTray || !shownKeys.Contains(kv.Key)) && kv.Value.Icon.Visible) kv.Value.Icon.Visible = false;

            foreach (var d in shown)
            {
                var ds = Settings.For(d.Key);
                TrayEntry e = null;
                if (useTray)
                {
                    entries.TryGetValue(d.Key, out e);
                    if (e == null)
                    {
                        e = new TrayEntry();
                        e.Icon = new NotifyIcon();
                        string k = d.Key;
                        e.Icon.ContextMenuStrip = BuildMenu(k);
                        e.Icon.MouseClick += (s, ev) => { if (ev.Button == MouseButtons.Left) ToggleFlyout(); };
                        e.Icon.DoubleClick += (s, ev) => OpenSettings(k);
                        entries[d.Key] = e;
                    }
                    visible++;

                    string style = StyleFor(ds);
                    string icon = IconFor(ds, d.Kind, size <= 20);
                    string rk = string.Join("|", new[] { style, icon, ds.CustomImage ?? "", ds.CustomText ?? "", d.Percent.ToString(), d.Charging.ToString(), d.Connected.ToString(), light.ToString(), size.ToString(), Settings.LowThreshold.ToString() });
                    if (rk != e.RenderKey)
                    {
                        e.RenderKey = rk;
                        using (var bmp = Render.Draw(size, style, icon, ds.CustomImage, ds.CustomText, d.Percent, d.Charging, d.Connected, light, Settings.LowThreshold))
                        {
                            IntPtr h = bmp.GetHicon();
                            e.Icon.Icon = System.Drawing.Icon.FromHandle(h);
                            if (e.HIcon != IntPtr.Zero) Native.DestroyIcon(e.HIcon);
                            e.HIcon = h;
                        }
                    }

                    string tip = PanelRenderer.TipText(d);
                    if (tip.Length > 63) tip = tip.Substring(0, 63);
                    if (e.Icon.Text != tip) e.Icon.Text = tip;
                    if (!e.Icon.Visible) e.Icon.Visible = true;
                }
            }

            // warnings for every connected device — also the ones hidden from the taskbar
            foreach (var d in snap) CheckNotifications(d, NotifyName(d, snap));
            ShowHeld(snap);

            mainIcon.Visible = visible == 0 || mainIconUntil != DateTime.MinValue;
            if (visible == 0)
                mainIcon.Text = (DateTime.Now - started).TotalSeconds < 20 ? L.T("tray.searching") : L.T("tray.none");
            if (dirty) Settings.Save();
            UpdateAnimTimer();
            if (dashboard != null && !dashboard.IsDisposed) dashboard.DataChanged();
            if (flyout != null && !flyout.IsDisposed) flyout.DataChanged();
        }
    }
}
