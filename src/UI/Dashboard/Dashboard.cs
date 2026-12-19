using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Arctery
{
    class Dashboard : Form
    {
        readonly TrayApp app;
        readonly SidePanel side;
        readonly Panel content;
        readonly List<NavItem> navs = new List<NavItem>();
        readonly Dictionary<string, Control> pages = new Dictionary<string, Control>();
        readonly System.Windows.Forms.Timer anim;
        readonly System.Windows.Forms.Timer stats;
        string current;
        bool loading;

        // "Devices" page
        StackPanel listStack, editStack;
        readonly Dictionary<string, DeviceCard> cards = new Dictionary<string, DeviceCard>();
        string listSig = null;   // null: the list was never built, so an empty list still gets built (and hides the editor)
        string selKey;
        DeviceCard headCard;
        HistoryChart chart;
        DarkTextBox nameBox, textBox;
        Segmented iconSrc;
        DropDown trayStyle;   // a list, not four segments: the editor column is narrow and the row text was cut off
        SettingRow trayStyleRow;
        IconGrid grid;
        DropZone drop;
        Swatches colorSw;
        SectionLabel colorLabel;
        Toggle showToggle;
        SettingRow emptyRow;
        readonly List<Control> editorControls = new List<Control>();

        PanelPreview preview;
        SettingRow statsRow;
        TimeSpan lastCpu;
        DateTime lastCpuAt;

        // Esc closes the window, like other small settings windows
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public Dashboard(TrayApp app)
        {
            this.app = app;
            Text = "Arctery";
            Icon = TrayApp.AppIcon(32);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.UiFont(10f, false);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(Theme.P(1200), (int)(wa.Width * 0.94)), Math.Min(Theme.P(800), (int)(wa.Height * 0.92)));
            MinimumSize = new Size(Math.Min(Theme.P(960), wa.Width), Math.Min(Theme.P(600), wa.Height));

            content = new Panel();
            content.Dock = DockStyle.Fill;
            content.BackColor = Theme.Bg;
            side = new SidePanel();
            side.Dock = DockStyle.Left;
            side.Width = Theme.P(240);
            Controls.Add(content);
            Controls.Add(side);

            AddNav("devices", "lucide:battery-medium", L.T("nav.devices"));
            AddNav("panel", "lucide:panel-bottom", L.T("nav.panel"));
            AddNav("notify", "lucide:bell", L.T("nav.notify"));
            AddNav("general", "lucide:settings", L.T("nav.general"));
            AddNav("about", "lucide:info", L.T("nav.about"));
            // About sits at the bottom of the sidebar, above the update button, like in most apps
            footer = new SideFooter();
            side.Controls.Add(footer);
            side.Resize += (s, e) => PlaceBottom();
            PlaceBottom();
            // the updater reports from its own thread
            Action onUpdate = () => { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)(() => { UpdateUpdateRow(); footer.Refresh2(); })); };
            Updater.Changed += onUpdate;
            FormClosed += (s, e) => Updater.Changed -= onUpdate;
            // a window that is disposed without being shown (warm-up, self-test) never raises FormClosed
            Disposed += (s, e) => Updater.Changed -= onUpdate;
            UpdateUpdateRow();

            anim = new System.Windows.Forms.Timer();
            anim.Interval = 66;
            anim.Tick += (s, e) => AnimTick();
            anim.Start();

            stats = new System.Windows.Forms.Timer();
            stats.Interval = 2000;
            stats.Tick += (s, e) => UpdateStats();

            // paint diagnostics (only if the debug.paint file contains "1")
            string dbgFile = Path.Combine(Log.Dir, "debug.paint");
            DarkControl.PaintDebug = false;
            try { DarkControl.PaintDebug = File.Exists(dbgFile) && File.ReadAllText(dbgFile).Trim() == "1"; } catch { }
            if (DarkControl.PaintDebug)
            {
                var dbg = new System.Windows.Forms.Timer();
                dbg.Interval = 2000;
                dbg.Tick += (s, e) =>
                {
                    if (DarkControl.PaintCounts.Count == 0) return;
                    Log.Write("Paint 2s: " + string.Join(", ", DarkControl.PaintCounts.OrderByDescending(p => p.Value).Select(p => p.Key + "=" + p.Value)));
                    DarkControl.PaintCounts.Clear();
                };
                dbg.Start();
                FormClosed += (s, e) => dbg.Dispose();
            }

            IconLib.Hold();   // the icon gallery needs the icon data; released in Dispose (a closed window is disposed)
            iconsHeld = true;
            ShowPage("devices");
            DataChanged();
            // show the window only once it is fully painted — no white flash
            Opacity = 0;
        }

        public bool StayInvisible; // snapshots and the self-test: the window stays fully transparent

        protected override bool ShowWithoutActivation { get { return TrayApp.Shooting; } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Refresh();
            Opacity = StayInvisible ? 0 : 1;
        }

        bool iconsHeld;

        protected override void Dispose(bool disposing)
        {
            if (iconsHeld) { iconsHeld = false; IconLib.Release(); }
            if (disposing)
            {
                anim.Stop();
                stats.Stop();
                anim.Dispose();
                stats.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(Handle, Theme.Bg, false);
        }

        // The whole window is rendered off-screen and shown in one frame — no partial "flicker".
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x02000000; // WS_EX_COMPOSITED
                return cp;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            anim.Stop();
            stats.Stop();
            if (!TrayApp.TestMode) TrayApp.Settings.Save();
            base.OnFormClosed(e);
        }

        SideFooter footer;

        void PlaceBottom()
        {
            // "Check for updates" as the last item, About right above it, both like the menu items at the top
            int w = side.Width - 1, h = Theme.P(40);
            footer.SetBounds(0, side.Height - h - Theme.P(16), w, h);
            var about = navs.FirstOrDefault(n => (string)n.Tag == "about");
            if (about != null) about.SetBounds(0, footer.Top - Theme.P(44), w, h);
        }

        void AddNav(string id, string icon, string text)
        {
            var n = new NavItem(icon, text);
            n.Tag = id;
            n.SetBounds(0, Theme.P(92) + navs.Count * Theme.P(44), Theme.P(240) - 1, Theme.P(40));
            n.Click += (s, e) => ShowPage(id);
            side.Controls.Add(n);
            navs.Add(n);
        }

        void ShowPage(string id)
        {
            if (current == id) return;
            current = id;
            foreach (var n in navs)
            {
                n.Selected = (string)n.Tag == id;
                n.Invalidate();
            }
            Control page;
            content.SuspendLayout();
            if (!pages.TryGetValue(id, out page))
            {
                switch (id)
                {
                    case "devices": page = BuildDevices(); break;
                    case "panel": page = BuildPanel(); break;
                    case "notify": page = BuildNotify(); break;
                    case "general": page = BuildGeneral(); break;
                    default: page = BuildAbout(); break;
                }
                pages[id] = page;
                content.Controls.Add(page);
            }
            page.Visible = true;
            page.BringToFront();
            foreach (var kv in pages) if (kv.Key != id) kv.Value.Visible = false;
            content.ResumeLayout(true);
            if (id == "about") { UpdateStats(); stats.Start(); } else stats.Stop();
        }

        public void ShowPageFor(string id) { ShowPage(id); }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr rgn, uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr h, int index);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int SetWindowLong(IntPtr h, int index, int value);

        // The interface language changed: the same window rebuilds its pages with drawing switched off and shows the
        // result in one go — no second window, no flicker, the open page and the chosen device stay.
        // While it repaints, the window is "composited": Windows draws it with all its child controls into one
        // buffer and shows the finished picture at once, instead of control after control.
        public void Relocalize(string page)
        {
            const int WM_SETREDRAW = 0x000B, GWL_EXSTYLE = -20, WS_EX_COMPOSITED = 0x02000000;
            string keep = selKey, show = page ?? current ?? "devices";
            int ex = GetWindowLong(Handle, GWL_EXSTYLE);
            SetWindowLong(Handle, GWL_EXSTYLE, ex | WS_EX_COMPOSITED);
            SendMessage(Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            try
            {
                stats.Stop();
                content.SuspendLayout();
                foreach (var p in pages.Values) { content.Controls.Remove(p); p.Dispose(); }
                pages.Clear();
                cards.Clear();
                editorControls.Clear();
                listSig = null;
                selKey = null;
                preview = null;
                statsRow = null;
                emptyRow = null;
                current = null;
                content.ResumeLayout(false);
                foreach (var n in navs)
                {
                    n.Text = L.T("nav." + (string)n.Tag);
                    n.AccessibleName = n.Text;
                }
                ShowPage("devices");
                DataChanged();
                if (keep != null && cards.ContainsKey(keep)) Select(keep);
                ShowPage(show);
            }
            finally
            {
                SendMessage(Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                // RDW_ERASE | RDW_FRAME | RDW_INVALIDATE | RDW_ALLCHILDREN | RDW_UPDATENOW
                RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x4 | 0x400 | 0x1 | 0x80 | 0x100);
                // back to normal drawing a moment later (composited drawing makes animations slower)
                var t = new System.Windows.Forms.Timer();
                t.Interval = 400;
                t.Tick += (o, e) =>
                {
                    t.Stop();
                    t.Dispose();
                    // the style the window had before, which is composited too (see CreateParams); a window closed
                    // in the meantime must not get a new handle
                    if (!IsDisposed && IsHandleCreated) SetWindowLong(Handle, GWL_EXSTYLE, ex);
                };
                t.Start();
            }
        }

        // for UI snapshots: open an icon tab
        public Control IconGallery { get { return grid; } }
        public StackPanel EditorStack { get { return editStack; } }   // for snapshots of the display rows
        public Control TrayStyleRow { get { return trayStyleRow; } }
        public Segmented IconSource { get { return iconSrc; } }

        public void ShowIconTab(int tab)
        {
            if (iconSrc == null || selKey == null) return;
            iconSrc.Selected = tab;
            IconSourceChanged(false);
        }

        public void SelectDevice(string key)
        {
            ShowPage("devices");
            Select(key);
        }

        public Control CurrentPage
        {
            get
            {
                Control p;
                return current != null && pages.TryGetValue(current, out p) ? p : null;
            }
        }

        void Save()
        {
            if (TrayApp.TestMode)
            {
                if (preview != null) preview.Invalidate();
                return;
            }
            TrayApp.Settings.Save();
            app.Sync();
            if (preview != null) preview.Invalidate();
            foreach (var c in cards.Values) c.Invalidate();
            if (headCard != null) headCard.Invalidate();
        }

        static Page MakePage(string title, string subtitle, out StackPanel stack)
        {
            var page = new Page();
            stack = new StackPanel();
            stack.Dock = DockStyle.Fill;
            page.Controls.Add(stack);
            page.Controls.Add(new PageHeader(title, subtitle));
            return page;
        }

        class Page : Panel
        {
            public Page()
            {
                Dock = DockStyle.Fill;
                BackColor = Theme.Bg;
            }
        }

        static SettingRow Row(string icon, string title, string desc, Control right)
        {
            return new SettingRow(icon, title, desc, right);
        }

        static Toggle MakeToggle(bool value, Action<bool> set, Action after)
        {
            var t = new Toggle();
            t.Checked = value;
            t.Changed += (s, e) => { set(t.Checked); if (after != null) after(); };
            return t;
        }

        static Segmented MakeSeg(string[] labels, string[] values, string current, Action<string> set, Action after)
        {
            var sg = new Segmented(labels);
            int idx = Array.IndexOf(values, current ?? "");
            sg.Selected = idx < 0 ? 0 : idx;
            sg.Changed += (s, e) => { set(values[sg.Selected]); if (after != null) after(); };
            return sg;
        }

        // ================================================================ "Devices"

        static readonly string[] TrayVals = { "", "combo", "number", "ring" };

        Control BuildDevices()
        {
            var page = new Page();
            editStack = new StackPanel();
            editStack.Dock = DockStyle.Fill;
            editStack.Padding = new Padding(Theme.P(12), Theme.P(6), Theme.P(28), Theme.P(28));
            listStack = new StackPanel();
            listStack.Dock = DockStyle.Left;
            listStack.Width = Theme.P(380);
            listStack.Padding = new Padding(Theme.P(28), Theme.P(6), Theme.P(10), Theme.P(28));
            page.Controls.Add(editStack);
            page.Controls.Add(listStack);
            page.Controls.Add(new PageHeader(L.T("nav.devices"), L.T("dev.sub")));

            emptyRow = Row("lucide:bluetooth", L.T("dev.empty"), L.T("dev.empty.desc"), null);
            listStack.Controls.Add(emptyRow);

            headCard = new DeviceCard(null, false);
            headCard.Interactive = false;
            chart = new HistoryChart();

            nameBox = new DarkTextBox(L.T("dev.name.ph"));
            nameBox.Box.TextChanged += (s, e) =>
            {
                if (loading || selKey == null) return;
                TrayApp.Settings.For(selKey).CustomName = nameBox.Box.Text.Trim();
                Save();
            };

            iconSrc = new Segmented(L.T("tab.auto"), L.T("tab.icons"), L.T("tab.text"), L.T("tab.image"));
            iconSrc.Changed += (s, e) => IconSourceChanged(true);

            grid = new IconGrid();
            grid.AccessibleName = L.T("tab.icons");   // not in a row, so no row title to read
            grid.Changed += (s, e) =>
            {
                if (selKey == null || string.IsNullOrEmpty(grid.Selected)) return;
                var ds = TrayApp.Settings.For(selKey);
                ds.IconId = grid.Selected;
                Remember(ds, grid.Selected);
                Save();
            };

            textBox = new DarkTextBox(L.T("dev.text.ph"));
            textBox.Box.MaxLength = 2;
            textBox.Box.TextChanged += (s, e) =>
            {
                if (loading || selKey == null) return;
                var ds = TrayApp.Settings.For(selKey);
                ds.CustomText = textBox.Box.Text.Trim();
                ds.IconId = "text";
                Save();
            };

            drop = new DropZone();
            drop.Picked = PickImage;

            colorSw = new Swatches(Swatches.IconColors, false);
            colorSw.AccessibleName = L.T("dev.color");
            colorLabel = new SectionLabel(L.T("dev.color"));
            colorSw.Changed += (s, e) =>
            {
                if (selKey == null) return;
                TrayApp.Settings.For(selKey).IconColor = colorSw.Selected;
                colorLabel.Hint = Swatches.Describe(colorSw.Selected, false);
                colorLabel.Invalidate();
                Save();
            };

            showToggle = new Toggle();
            showToggle.Changed += (s, e) =>
            {
                if (selKey == null) return;
                TrayApp.Settings.For(selKey).Hidden = !showToggle.Checked;
                Save();
            };

            trayStyle = new DropDown(new[] { L.T("style.default"), L.T("style.combo"), L.T("style.number"), L.T("style.ring") }, 0);
            trayStyle.Changed += (s, e) =>
            {
                if (selKey == null) return;
                TrayApp.Settings.For(selKey).Style = TrayVals[trayStyle.Selected];
                Save();
            };
            trayStyleRow = Row("lucide:layout-grid", L.T("dev.traystyle"), L.T("dev.traystyle.desc"), trayStyle);

            var reset = new FlatButton(L.T("btn.reset"), false, "lucide:rotate-ccw");
            reset.Click += (s, e) =>
            {
                if (selKey == null) return;
                var old = TrayApp.Settings.For(selKey);
                var fresh = new DeviceSettings();
                fresh.LastName = old.LastName;
                fresh.Source = old.Source;
                fresh.Kind = old.Kind;
                TrayApp.Settings.Devices[selKey] = fresh;
                Save();
                LoadEditor();
            };

            editorControls.Add(headCard);
            editorControls.Add(chart);
            editorControls.Add(new SectionLabel(L.T("dev.name")));
            editorControls.Add(nameBox);
            editorControls.Add(colorLabel);
            editorControls.Add(colorSw);
            editorControls.Add(new SectionLabel(L.T("dev.display")));
            editorControls.Add(Row("lucide:monitor", L.T("dev.show"), L.T("dev.show.desc"), showToggle));
            editorControls.Add(trayStyleRow);
            editorControls.Add(Row("lucide:wand-sparkles", L.T("dev.reset"), L.T("dev.reset.desc"), reset));
            // For a device that is not connected: an old headset, a mouse given away. A connected one would be
            // back on the next poll, so the row is dimmed and says how to hide it instead.
            var forget = new FlatButton(L.T("btn.forget"), false, "lucide:trash-2");
            forget.Click += (s, e) =>
            {
                if (selKey == null) return;
                var d = app.LastSnapshot.FirstOrDefault(x => x.Key == selKey);
                if (d != null && d.Connected) return;
                string k = selKey;
                if (TrayApp.TestMode) return; // self-test: no modal dialog, nothing deleted
                if (!ConfirmDialog.Ask(this, L.F("dev.forget.ask", DeviceName(k)), L.T("dev.forget.warn"), L.T("btn.forget"), "lucide:trash-2")) return;
                // false: it connected while the question was open
                if (!Store.Remove(k)) { UpdateForget(); return; }
                TrayApp.Settings.Devices.Remove(k);
                TrayApp.Settings.Forgotten = Store.Forgotten();
                History.Forget(k);
                Save();
                selKey = null;
                listSig = null;
                if (!TrayApp.TestMode) app.SourcesChanged();
                RefreshList();
            };
            forgetRow = Row("lucide:trash-2", L.T("dev.forget"), L.T("dev.forget.desc"), forget);
            editorControls.Add(forgetRow);
            // the icon picker goes last: the gallery is long, everything else stays within reach above it
            editorControls.Add(new SectionLabel(L.T("dev.icon")));
            editorControls.Add(iconSrc);
            editorControls.Add(grid);
            editorControls.Add(textBox);
            editorControls.Add(drop);
            foreach (var c in editorControls) editStack.Controls.Add(c);

            // do not stretch the segmented switch to the full width
            iconSrc.Width = iconSrc.PreferredW();
            return page;
        }

        void PickImage(string file)
        {
            if (selKey == null) return;
            try
            {
                string dir = Path.Combine(Log.Dir, "icons");
                Directory.CreateDirectory(dir);
                string safe = Regex.Replace(selKey, @"[^\w\-]", "_");
                string dst = Path.Combine(dir, safe + "_" + DateTime.Now.Ticks + Path.GetExtension(file).ToLowerInvariant());
                File.Copy(file, dst, true);
                var ds = TrayApp.Settings.For(selKey);
                Render.ForgetImage(ds.CustomImage);
                ds.CustomImage = dst;
                ds.IconId = "custom";
                drop.ImagePath = dst;
                drop.Invalidate();
                Save();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, L.F("err.image", ex.Message), Text);
            }
        }

        // icon source tabs: 0 Auto, 1 Icons (gallery), 2 Text, 3 Image
        static int SourceOf(DeviceSettings ds)
        {
            string id = ds.IconId ?? "";
            if (id == "")
            {
                if (!string.IsNullOrEmpty(ds.Icon) && ds.Icon != "auto")
                {
                    if (ds.Icon == "custom") return 3;
                    if (ds.Icon == "text") return 2;
                    return 1;
                }
                return 0;
            }
            if (id == "text") return 2;
            if (id == "custom") return 3;
            return 1;
        }

        // Remember the last gallery icon — it comes back after trying Text or Image.
        static void Remember(DeviceSettings ds, string id)
        {
            if (id != null && (IconLib.IsVector(id) || id.StartsWith("fluent:"))) ds.LastIcon = id;
        }

        void IconSourceChanged(bool user)
        {
            if (selKey == null) return;
            var ds = TrayApp.Settings.For(selKey);
            int src = iconSrc.Selected;
            grid.Visible = src == 1;
            textBox.Visible = src == 2;
            drop.Visible = src == 3;
            DevKind kind = KindOf(selKey);
            if (src == 1)
            {
                // the device's own kind first, then the rest in the usual order
                int first = IconLib.GroupFor(kind);
                var groups = new List<KeyValuePair<string, string[]>>();
                if (first >= 0) groups.Add(new KeyValuePair<string, string[]>(L.T("grp." + IconLib.GroupNames[first]), IconLib.Groups[first]));
                for (int i = 0; i < IconLib.Groups.Length; i++)
                    if (i != first) groups.Add(new KeyValuePair<string, string[]>(L.T("grp." + IconLib.GroupNames[i]), IconLib.Groups[i]));
                grid.SetGroups(groups);
                string id;
                if (SourceOf(ds) == 1) id = TrayApp.IconFor(ds, kind);                              // an icon is already selected
                else id = !string.IsNullOrEmpty(ds.LastIcon) ? ds.LastIcon : IconLib.ForKind(TrayApp.Settings.DefaultIconPack, kind);
                grid.Selected = id;
                if (user && ds.IconId != id)
                {
                    ds.IconId = id;
                    Remember(ds, id);
                    Save();
                }
            }
            if (user)
            {
                if (src == 0) { Remember(ds, ds.IconId); ds.IconId = ""; ds.Icon = "auto"; Save(); }
                else if (src == 2)
                {
                    Remember(ds, ds.IconId);
                    // do not set empty text — the icon changes as soon as the user types something
                    if (!string.IsNullOrEmpty(ds.CustomText)) { ds.IconId = "text"; Save(); }
                    else textBox.Box.Focus();
                }
                else if (src == 3)
                {
                    Remember(ds, ds.IconId);
                    if (!string.IsNullOrEmpty(ds.CustomImage) && File.Exists(ds.CustomImage)) { ds.IconId = "custom"; Save(); }
                }
            }
            drop.ImagePath = ds.CustomImage;
            drop.Invalidate();
            editStack.PerformLayout();
        }

        DevKind KindOf(string key)
        {
            var d = app.LastSnapshot.FirstOrDefault(x => x.Key == key);
            if (d != null) return d.Kind;
            var ds = TrayApp.Settings.For(key);
            try { return (DevKind)Enum.Parse(typeof(DevKind), ds.Kind ?? "Other"); }
            catch { return DevKind.Other; }
        }

        void Select(string key)
        {
            selKey = key;
            foreach (var kv in cards)
            {
                bool s = kv.Key == key;
                if (kv.Value.Selected != s) { kv.Value.Selected = s; kv.Value.Invalidate(); }
            }
            LoadEditor();
        }

        void LoadEditor()
        {
            bool has = selKey != null;
            foreach (var c in editorControls) c.Visible = has;
            if (!has) return;
            var ds = TrayApp.Settings.For(selKey);
            loading = true;
            try
            {
                headCard.Key = selKey;
                headCard.State = app.LastSnapshot.FirstOrDefault(x => x.Key == selKey);
                headCard.Invalidate();
                UpdateForget();
                chart.Key = selKey;
                chart.Invalidate();
                nameBox.Box.Text = ds.CustomName ?? "";
                textBox.Box.Text = ds.CustomText ?? "";
                colorSw.Selected = ds.IconColor ?? "";
                colorLabel.Hint = Swatches.Describe(ds.IconColor, false);
                colorLabel.Invalidate();
                showToggle.Checked = !ds.Hidden;
                int ti = Array.IndexOf(TrayVals, ds.Style ?? "");
                trayStyle.Selected = ti < 0 ? 0 : ti;
                trayStyleRow.Enabled = (TrayApp.Settings.DisplayMode ?? "panel") != "panel";
                Remember(ds, ds.IconId);
                iconSrc.Selected = SourceOf(ds);
                IconSourceChanged(false);
            }
            finally { loading = false; }
            editStack.PerformLayout();
        }


        void RefreshList()
        {
            if (listStack == null) return;
            var snap = app.LastSnapshot;
            var keys = new List<string>();
            foreach (var d in snap) keys.Add(d.Key);
            foreach (var kv in TrayApp.Settings.Devices)
            {
                if (keys.Contains(kv.Key) || kv.Key.StartsWith("sample:")) continue;
                if (kv.Value != null && !Store.Allowed(kv.Value.Source)) continue; // source turned off — the device is not shown
                keys.Add(kv.Key);
            }
            keys = keys.OrderBy(k =>
            {
                var d = snap.FirstOrDefault(x => x.Key == k);
                return d != null && d.Connected ? 0 : 1;
            }).ThenBy(k => TrayApp.KindOrder(KindOf(k))).ThenBy(k => k).ToList();

            string sig = string.Join("|", keys);
            if (sig != listSig)
            {
                listSig = sig;
                listStack.SuspendLayout();
                foreach (var c in cards.Values) { listStack.Controls.Remove(c); c.Dispose(); }
                cards.Clear();
                foreach (var k in keys)
                {
                    var card = new DeviceCard(k, false);
                    string key = k;
                    card.Picked += (s, e) => Select(key);
                    cards[k] = card;
                    listStack.Controls.Add(card);
                }
                emptyRow.Visible = keys.Count == 0;
                listStack.ResumeLayout();
                listStack.PerformLayout();
                if (selKey == null || !cards.ContainsKey(selKey)) Select(keys.Count > 0 ? keys[0] : null);
                else Select(selKey);
            }
            foreach (var kv in cards)
            {
                kv.Value.State = snap.FirstOrDefault(x => x.Key == kv.Key);
                kv.Value.Invalidate();
            }
            if (selKey != null && headCard != null)
            {
                headCard.State = snap.FirstOrDefault(x => x.Key == selKey);
                headCard.Invalidate();
                chart.Invalidate();
                UpdateForget();
            }
        }

        // snapshot: the "Remove from the list" row for a connected or a disconnected device (null if there is none)
        internal Control ForgetRowFor(bool connected)
        {
            foreach (var kv in cards)
            {
                var st = app.LastSnapshot.FirstOrDefault(x => x.Key == kv.Key);
                if ((st != null && st.Connected) != connected) continue;
                Select(kv.Key);
                return forgetRow;
            }
            return null;
        }

        // "Remove from the list" works only while the device is not connected
        void UpdateForget()
        {
            if (forgetRow == null) return;
            var st = headCard != null ? headCard.State : null;
            bool on = st == null || !st.Connected;
            if (forgetRow.Enabled == on && forgetRow.Desc != null) return;
            forgetRow.Enabled = on;
            forgetRow.SetDesc(L.T(on ? "dev.forget.desc" : "dev.forget.busy"));
        }

        string DeviceName(string key)
        {
            var ds = TrayApp.Settings.For(key);
            if (!string.IsNullOrEmpty(ds.CustomName)) return ds.CustomName;
            var d = app.LastSnapshot.FirstOrDefault(x => x.Key == key);
            if (d != null) return TrayApp.BaseName(d.Name, d.Kind);
            return ds.LastName != null ? TrayApp.BaseName(ds.LastName, KindOf(key)) : key;
        }

        // Called on any data change (from TrayApp.Sync).
        class SourceRow
        {
            public SettingRow Row;
            public string Prefix, Base;
            public Func<bool> On;
        }

        readonly List<SourceRow> sourceRows = new List<SourceRow>();

        // "Working — devices connected: 2" while a source delivers devices, otherwise what it needs to work
        void UpdateSources()
        {
            foreach (var r in sourceRows)
            {
                int n = r.On() ? app.LastSnapshot.Count(d => d.Connected && (d.Source ?? "").StartsWith(r.Prefix, StringComparison.Ordinal)) : 0;
                string desc = n > 0 ? L.F("src.found", n) : r.Base;
                if (r.Row.Desc != desc) r.Row.SetDesc(desc);
            }
        }

        public void DataChanged()
        {
            RefreshList();
            UpdateSources();
            if (preview != null) preview.Invalidate();
            int connected = app.LastSnapshot.Count(d => d.Connected);
            // how many are connected: under the app name, on every page
            if (side.Connected != connected) { side.Connected = connected; side.Invalidate(); }
        }

        void AnimTick()
        {
            if (WindowState == FormWindowState.Minimized || !Visible) return;
            if (!TrayApp.Settings.PanelAnimate) return;
            foreach (var c in cards.Values) if (c.Animating && c.Visible) c.Invalidate();
            if (headCard != null && headCard.Visible && headCard.Animating) headCard.Invalidate();
            if (preview != null && preview.Visible && preview.Animating) preview.Invalidate();
        }

        // ================================================================ "Taskbar"

        Control BuildPanel()
        {
            StackPanel st;
            var page = MakePage(L.T("nav.panel"), L.T("panel.sub"), out st);
            var s = TrayApp.Settings;
            Action after = () => Save();

            var panelRows = new List<Control>();
            var trayRows = new List<Control>();
            SettingRow barRow = null;
            Action refresh = () =>
            {
                string mode = s.DisplayMode ?? "panel";
                foreach (var r in panelRows) r.Enabled = mode != "tray";
                foreach (var r in trayRows) r.Enabled = mode != "panel";
                if (barRow != null) barRow.Enabled = mode != "tray" && s.PanelSize != "compact";
                if (trayStyleRow != null) trayStyleRow.Enabled = mode != "panel";
            };

            preview = new PanelPreview();
            st.Controls.Add(preview);
            panelRows.Add(preview);

            st.Controls.Add(new SectionLabel(L.T("sec.place")));
            st.Controls.Add(Row("lucide:panel-bottom", L.T("panel.where"), L.T("panel.where.desc"),
                MakeSeg(new[] { L.T("where.panel"), L.T("where.tray"), L.T("where.both") }, new[] { "panel", "tray", "both" }, s.DisplayMode,
                        v => { s.DisplayMode = v; refresh(); }, after)));
            var back = new FlatButton(L.T("btn.resetpos"), false, "lucide:rotate-ccw");
            back.Click += (o, e) => { s.PanelOffset = 0; Save(); };
            var posRow = Row("lucide:monitor", L.T("panel.pos"), L.T("panel.pos.desc"), back);
            st.Controls.Add(posRow);
            panelRows.Add(posRow);

            st.Controls.Add(new SectionLabel(L.T("sec.look")));
            var sizeRow = Row("lucide:layout-grid", L.T("panel.size"), null,
                MakeSeg(new[] { L.T("size.compact"), L.T("size.normal"), L.T("size.large") }, new[] { "compact", "normal", "large" }, s.PanelSize,
                        v => { s.PanelSize = v; refresh(); }, after));
            st.Controls.Add(sizeRow);
            panelRows.Add(sizeRow);
            barRow = Row("lucide:battery-medium", L.T("panel.bar"), L.T("panel.bar.desc"),
                MakeSeg(new[] { L.T("bar.bar"), L.T("bar.battery"), L.T("bar.none") }, new[] { "bar", "battery", "none" }, s.PanelBar, v => s.PanelBar = v, after));
            st.Controls.Add(barRow);
            // percent color: by level, white, accent or custom (color picker)
            string[] numVals = { "level", "white", "accent", "custom" };
            Func<int> numIdx = () => (s.PanelNumberColor ?? "").StartsWith("#") ? 3 : Math.Max(0, Array.IndexOf(numVals, s.PanelNumberColor ?? "level"));
            Func<string> numDesc = () => s.PanelNumberColor == "accent" ? L.T("num.accent.desc") : null;
            var numSeg = new Segmented(L.T("num.level"), L.T("num.white"), L.T("num.accent"), L.T("num.custom"));
            numSeg.Selected = numIdx();
            numSeg.Dot = i =>
            {
                Color c;
                if (i == 3 && (TrayApp.TryParseHex(s.PanelNumberColor, out c) || TrayApp.TryParseHex(s.PanelNumberCustom, out c))) return c;
                if (i == 2) return TrayApp.AccentColor();
                return null;
            };
            numSeg.Width = numSeg.PreferredW();
            var numRow = Row("lucide:palette", L.T("panel.numcolor"), numDesc(), numSeg);
            Action pickOwn = () =>
            {
                string picked;
                if (TrayApp.TestMode) picked = "#4C8DFF"; // self-test: no modal dialog
                else
                {
                    Color cur;
                    if (!TrayApp.TryParseHex(s.PanelNumberColor, out cur) && !TrayApp.TryParseHex(s.PanelNumberCustom, out cur)) cur = TrayApp.AccentColor();
                    picked = ColorPicker.Pick(this, cur);
                }
                if (picked != null) { s.PanelNumberColor = picked; s.PanelNumberCustom = picked; }
            };
            numSeg.Changed += (o, e) =>
            {
                Color mem;
                if (numSeg.Selected != 3) s.PanelNumberColor = numVals[numSeg.Selected];
                else if (TrayApp.TryParseHex(s.PanelNumberCustom, out mem)) s.PanelNumberColor = s.PanelNumberCustom; // restore the custom color
                else pickOwn();                                                                                      // no custom color yet — pick one
                numSeg.Selected = numIdx(); // the picker was cancelled — restore the previous option
                numSeg.Width = numSeg.PreferredW();
                numRow.SetDesc(numDesc());
                numRow.PerformLayout();
                numSeg.Invalidate();
                Save();
            };
            numSeg.Reclicked += (o, e) =>
            {
                if (numSeg.Selected != 3) return;
                pickOwn();
                numRow.SetDesc(numDesc());
                numSeg.Invalidate();
                Save();
            };
            st.Controls.Add(numRow);
            panelRows.Add(numRow);
            var pctRow = Row("lucide:type", L.T("panel.pct"), null, MakeToggle(s.PanelPercentSign, v => s.PanelPercentSign = v, after));
            st.Controls.Add(pctRow);
            panelRows.Add(pctRow);
            st.Controls.Add(Row("lucide:battery-charging", L.T("panel.anim"), L.T("panel.anim.desc"),
                MakeToggle(s.PanelAnimate, v => s.PanelAnimate = v, after)));
            st.Controls.Add(Row("lucide:sparkles", L.T("panel.pack"), L.T("panel.pack.desc"),
                MakeSeg(new[] { "Material", "Phosphor", "Lucide", "Tabler", "Windows" }, new[] { "material", "phosphor", "lucide", "tabler", "fluent" }, s.DefaultIconPack, v => s.DefaultIconPack = v, after)));

            st.Controls.Add(new SectionLabel(L.T("sec.tray")));
            var trayRow = Row("lucide:layout-grid", L.T("dev.traystyle"), L.T("dev.traystyle.desc"),
                MakeSeg(new[] { L.T("style.combo"), L.T("style.number"), L.T("style.ring") }, new[] { "combo", "number", "ring" }, s.DefaultStyle, v => s.DefaultStyle = v, after));
            st.Controls.Add(trayRow);
            trayRows.Add(trayRow);
            refresh();
            return page;
        }

        // ================================================================ "Notifications"

        Control BuildNotify()
        {
            StackPanel st;
            var page = MakePage(L.T("nav.notify"), L.T("notify.sub"), out st);
            var s = TrayApp.Settings;
            Action after = () => Save();

            SettingRow low = null, crit = null, full = null, fullAt = null, stayRow = null, holdRow = null, test = null;
            Action refresh = () =>
            {
                foreach (var r in new[] { low, crit, full, stayRow, holdRow, test }) if (r != null) r.Enabled = s.NotifyAll;
                if (fullAt != null) fullAt.Enabled = s.NotifyAll && s.NotifyFull;
            };
            Func<int, string> limitText = v => v >= 100 ? "100%" : L.F("notify.fullat.desc", v);

            st.Controls.Add(Row("lucide:bell", L.T("notify.master"), L.T("notify.master.desc"),
                MakeToggle(s.NotifyAll, v => { s.NotifyAll = v; refresh(); }, after)));
            st.Controls.Add(new SectionLabel(L.T("nav.notify")));
            low = Row("lucide:battery-low", L.T("notify.low"), L.F("notify.low.desc", s.LowThreshold),
                MakeToggle(s.Notify, v => s.Notify = v, after));
            st.Controls.Add(low);
            crit = Row("phosphor:battery-warning", L.T("notify.crit"), L.F("notify.crit.desc", s.CritLevel),
                MakeToggle(s.NotifyCritical, v => s.NotifyCritical = v, after));
            st.Controls.Add(crit);
            full = Row("lucide:battery-full", L.T("notify.full"), L.F("notify.full.desc", s.ChargeTarget),
                MakeToggle(s.NotifyFull, v => { s.NotifyFull = v; refresh(); }, after));
            st.Controls.Add(full);
            // many people unplug at 80–90 % to keep the battery healthy — the "charged" notice follows this limit
            var limit = new Slider(80, 100, s.ChargeTarget);
            limit.Step = 5;
            limit.StepLabels = true;
            fullAt = Row("lucide:battery-charging", L.T("notify.fullat"), limitText(s.ChargeTarget), limit);
            limit.Changed += (o, e) =>
            {
                s.FullAt = limit.Value;
                fullAt.SetDesc(limitText(limit.Value));
                full.SetDesc(L.F("notify.full.desc", limit.Value));
                Save();
            };
            st.Controls.Add(fullAt);

            // how long a card stays, and whether it waits for a full-screen game to end
            // a list: a few fixed times, a divider, then "until I'm back" and "until I close it"
            string[] stays = { "3", "5", "7", "10", "15", "30", null, "back", "close" };
            var stayText = new string[stays.Length];
            var stayDesc = new string[stays.Length];
            for (int i = 0; i < stays.Length; i++)
            {
                if (stays[i] == null) continue;
                bool secs = stays[i] != "back" && stays[i] != "close";
                stayText[i] = secs ? L.F("notify.stay.secs", stays[i]) : (stays[i] == "back" ? L.T("notify.stay.back") : L.T("notify.stay.close"));
                stayDesc[i] = secs ? L.F("notify.stay.secs.desc", stays[i]) : (stays[i] == "back" ? L.T("notify.stay.back.desc") : L.T("notify.stay.close.desc"));
            }
            var stay = new DropDown(stayText, Math.Max(0, Array.IndexOf(stays, s.ToastStay)));
            stayRow = Row("lucide:timer", L.T("notify.stay"), stayDesc[stay.Selected], stay);
            stay.Changed += (o, e) =>
            {
                s.ToastStay = stays[stay.Selected];
                stayRow.SetDesc(stayDesc[stay.Selected]);
                Save();
            };
            st.Controls.Add(stayRow);
            holdRow = Row("lucide:gamepad-2", L.T("notify.hold"), L.T("notify.hold.desc"),
                MakeToggle(s.HoldInGames, v => s.HoldInGames = v, after));
            st.Controls.Add(holdRow);
            var testBtn = new FlatButton(L.T("btn.test"), true, "lucide:bell");
            testBtn.Click += (o, e) => app.TestNotification();
            test = Row("lucide:sparkles", L.T("notify.test"), null, testBtn);
            st.Controls.Add(test);
            refresh();
            return page;
        }

        // ================================================================ "General"

        Control BuildGeneral()
        {
            StackPanel st;
            var page = MakePage(L.T("nav.general"), L.T("gen.sub"), out st);
            var s = TrayApp.Settings;
            Action after = () => Save();

            st.Controls.Add(new SectionLabel(L.T("sec.lang")));
            var lang = new LangButton(s.Language);
            lang.Changed += (o, e) =>
            {
                if (TrayApp.TestMode) return;
                s.Language = lang.Value;
                s.Save();
                // the window is recreated with the new labels — do it after the current click has been handled
                BeginInvoke(new Action(() => app.LanguageChanged("general")));
            };
            st.Controls.Add(Row("lucide:languages", L.T("gen.lang"), null, lang));

            st.Controls.Add(new SectionLabel(L.T("nav.general")));
            st.Controls.Add(Row("lucide:rotate-ccw", L.T("gen.autostart"), null,
                MakeToggle(s.Autostart, v => { s.Autostart = v; Autostart.Apply(v); }, after)));
            st.Controls.Add(Row("lucide:monitor-smartphone", L.T("gen.hide"), null,
                MakeToggle(s.HideDisconnected, v => s.HideDisconnected = v, after)));
            st.Controls.Add(Row("lucide:download", L.T("upd.auto"), L.T("upd.auto.desc"),
                MakeToggle(s.CheckUpdates, v => { s.CheckUpdates = v; if (v) Updater.CheckNow(); }, after)));

            st.Controls.Add(new SectionLabel(L.T("sec.sources")));
            // the name says what is switched off; the description shows whether the source is delivering devices right now
            sourceRows.Clear();
            Action sources = () => { if (!TrayApp.TestMode) app.SourcesChanged(); Save(); UpdateSources(); };
            var ghub = Row("lucide:app-window", "Logitech G HUB", L.T("src.ghub.desc"), MakeToggle(s.UseGHub, v => s.UseGHub = v, sources));
            sourceRows.Add(new SourceRow { Row = ghub, Prefix = "Logitech G HUB", Base = L.T("src.ghub.desc"), On = () => TrayApp.Settings.UseGHub });
            st.Controls.Add(ghub);
            var razer = Row("lucide:app-window", "Razer Synapse", L.T("src.razer.desc"), MakeToggle(s.UseRazer, v => s.UseRazer = v, sources));
            sourceRows.Add(new SourceRow { Row = razer, Prefix = "Razer Synapse", Base = L.T("src.razer.desc"), On = () => TrayApp.Settings.UseRazer });
            st.Controls.Add(razer);
            SettingRow dsExt = null;
            var ds = Row("lucide:gamepad-2", L.T("src.ds"), L.T("src.ds.desc"),
                MakeToggle(s.UseDualSense, v => { s.UseDualSense = v; if (dsExt != null) dsExt.Enabled = v; }, sources));
            sourceRows.Add(new SourceRow { Row = ds, Prefix = "DualSense", Base = L.T("src.ds.desc"), On = () => TrayApp.Settings.UseDualSense });
            st.Controls.Add(ds);
            dsExt = Row("lucide:bluetooth", L.T("src.dsext"), L.T("src.dsext.desc"),
                MakeToggle(s.DualSenseExtended, v => s.DualSenseExtended = v, after));
            dsExt.Enabled = s.UseDualSense;
            st.Controls.Add(dsExt);
            var bt = Row("lucide:bluetooth-connected", L.T("src.bt"), L.T("src.bt.desc"),
                MakeToggle(s.UseWindowsBluetooth, v => s.UseWindowsBluetooth = v, sources));
            sourceRows.Add(new SourceRow { Row = bt, Prefix = "Bluetooth Windows", Base = L.T("src.bt.desc"), On = () => TrayApp.Settings.UseWindowsBluetooth });
            st.Controls.Add(bt);
            var xbox = Row("lucide:gamepad", L.T("src.xbox"), L.T("src.xbox.desc"),
                MakeToggle(s.UseXbox, v => s.UseXbox = v, sources));
            sourceRows.Add(new SourceRow { Row = xbox, Prefix = XboxProvider.Src, Base = L.T("src.xbox.desc"), On = () => TrayApp.Settings.UseXbox });
            st.Controls.Add(xbox);
            var hid = Row("lucide:usb", L.T("src.hid"), L.T("src.hid.desc"),
                MakeToggle(s.UseHid, v => s.UseHid = v, sources));
            sourceRows.Add(new SourceRow { Row = hid, Prefix = HidBatteryProvider.Src, Base = L.T("src.hid.desc"), On = () => TrayApp.Settings.UseHid });
            st.Controls.Add(hid);
            // HeadsetControl is a separate free program: with it, a switch; without it, where to get it
            SettingRow hsc;
            if (HeadsetControlProvider.Find() != null)
            {
                hsc = Row("lucide:headset", L.T("src.hsc"), L.T("src.hsc.desc"),
                    MakeToggle(s.UseHeadsetControl, v => s.UseHeadsetControl = v, sources));
                sourceRows.Add(new SourceRow { Row = hsc, Prefix = HeadsetControlProvider.Src, Base = L.T("src.hsc.desc"), On = () => TrayApp.Settings.UseHeadsetControl });
            }
            else
            {
                var get = new FlatButton(L.T("btn.download"), false, "lucide:download");
                get.Click += (o, e) =>
                {
                    try { Process.Start(HeadsetControlProvider.Download); } catch { }
                    try { Directory.CreateDirectory(Log.Dir); Process.Start("explorer.exe", "\"" + Log.Dir + "\""); } catch { }
                };
                hsc = Row("lucide:headset", L.T("src.hsc"), L.T("src.hsc.missing"), get);
            }
            st.Controls.Add(hsc);
            UpdateSources();

            st.Controls.Add(new SectionLabel(L.T("sec.accent")));
            var acc = new Swatches(Swatches.AccentColors, true);
            acc.Selected = s.Accent ?? "";
            var accRow = Row("lucide:palette", L.T("sec.accent"), Swatches.Describe(s.Accent, true), acc);
            acc.Changed += (o, e) =>
            {
                s.Accent = acc.Selected;
                accRow.SetDesc(Swatches.Describe(acc.Selected, true));
                Save();
                Icon = TrayApp.AppIcon(32);
                Invalidate(true);
            };
            st.Controls.Add(accRow);

            st.Controls.Add(new SectionLabel(L.T("sec.files")));
            var open = new FlatButton(L.T("btn.open"), false, "lucide:folder-open");
            open.Click += (o, e) =>
            {
                try { Directory.CreateDirectory(Log.Dir); Process.Start("explorer.exe", "\"" + Log.Dir + "\""); } catch { }
            };
            st.Controls.Add(Row("lucide:folder-open", L.T("gen.folder"), Log.Dir, open));

            var saveBtn = new FlatButton(L.T("btn.backup"), false, "lucide:save");
            var saveRow = Row("lucide:save", L.T("bak.save"), L.T("bak.save.desc"), saveBtn);
            saveBtn.Click += (o, e) => SaveBackup(saveRow);
            st.Controls.Add(saveRow);
            var restoreBtn = new FlatButton(L.T("btn.restore"), false, "lucide:upload");
            restoreBtn.Click += (o, e) => RestoreBackup();
            st.Controls.Add(Row("lucide:upload", L.T("bak.restore"), L.T("bak.restore.desc"), restoreBtn));
            return page;
        }

        static string BackupFilter() { return L.T("bak.file") + "|*.zip"; }

        void SaveBackup(SettingRow row)
        {
            if (TrayApp.TestMode) return;
            using (var dlg = new SaveFileDialog())
            {
                dlg.Filter = BackupFilter();
                dlg.FileName = L.T("bak.file") + " " + DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".zip";
                dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                dlg.OverwritePrompt = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    Save();
                    Backup.Save(dlg.FileName);
                    row.SetDesc(L.F("bak.saved", Path.GetFileName(dlg.FileName)));
                    row.PerformLayout();
                }
                catch (Exception ex)
                {
                    Log.Write("Backup: save failed, " + ex.Message);
                    MessageBox.Show(this, L.F("bak.err", ex.Message), Text);
                }
            }
        }

        void RestoreBackup()
        {
            if (TrayApp.TestMode) return;
            string file;
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = BackupFilter();
                dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                file = dlg.FileName;
            }
            Backup.Info info;
            try { info = Backup.Check(file); }
            catch (Exception)
            {
                MessageBox.Show(this, L.T("bak.bad"), Text);
                return;
            }
            if (!ConfirmDialog.Ask(this, L.T("bak.ask"), L.F("bak.warn", Backup.When(info)), L.T("btn.restore"), "lucide:upload")) return;
            try { Backup.RestartToRestore(file); }
            catch (Exception ex)
            {
                Log.Write("Backup: restore failed, " + ex.Message);
                MessageBox.Show(this, ex.Message, Text);
            }
        }

        // ================================================================ "About"

        Control BuildAbout()
        {
            StackPanel st;
            var page = MakePage(L.T("nav.about"), L.T("about.sub"), out st);
            st.Controls.Add(new AboutHero());
            st.Controls.Add(new SectionLabel(L.T("sec.usage")));
            statsRow = Row("lucide:activity", L.T("about.res"), L.T("about.measuring"), null);
            st.Controls.Add(statsRow);
            st.Controls.Add(new SectionLabel(L.T("sec.updates")));
            updButton = new FlatButton(L.T("upd.check"), false, "lucide:download");
            updButton.Click += (o, e) =>
            {
                if (Updater.Latest != null) Updater.Install(err => { var a = TrayApp.Instance; if (a != null) a.UpdateFailedFromAnyThread(); });
                else Updater.CheckNow();
            };
            updRow = Row("lucide:download", "", "", updButton);
            st.Controls.Add(updRow);
            UpdateUpdateRow();
            st.Controls.Add(new SectionLabel(L.T("sec.help")));
            var report = new FlatButton(L.T("btn.report"), false, "lucide:file-text");
            report.Click += (o, e) =>
            {
                report.Enabled = false;   // the report takes a moment, a second click would only start it again
                DeviceReport.CreateAndShow(() => { if (!report.IsDisposed) report.Enabled = true; });
            };
            st.Controls.Add(Row("lucide:flag", L.T("about.report"), L.T("about.report.desc"), report));
            st.Controls.Add(new SectionLabel(L.T("sec.credits")));
            st.Controls.Add(Row("lucide:sparkles", L.T("about.icons"),
                "Material Symbols, Phosphor, Fluent UI, Pictogrammers, Lucide, Tabler", null));
            st.Controls.Add(Row("lucide:info", L.T("about.proto"), L.T("about.proto.desc"), null));
            var lic = new FlatButton(L.T("btn.view"), false, "lucide:file-text");
            lic.Click += (o, e) => OpenNotices();
            st.Controls.Add(Row("lucide:scale", L.T("about.lic"), L.T("about.lic.desc"), lic));
            return page;
        }

        SettingRow updRow;
        SettingRow forgetRow;   // enabled only for a device that is not connected
        FlatButton updButton;

        // the update row and the dot on About follow the updater (called on this window's thread)
        void UpdateUpdateRow()
        {
            var about = navs.FirstOrDefault(n => (string)n.Tag == "about");
            bool avail = Updater.Latest != null;
            if (about != null && about.Badge != avail) { about.Badge = avail; about.Invalidate(); }
            if (updRow == null || updRow.IsDisposed) return;
            string title, desc, btn;
            if (Updater.Installing) { title = L.F("upd.available", Updater.Latest); desc = L.T("upd.installing"); btn = L.T("upd.install"); }
            else if (avail) { title = L.F("upd.available", Updater.Latest); desc = L.T("upd.available.desc"); btn = L.T("upd.install"); }
            else
            {
                title = L.T("upd.current");
                long t = TrayApp.Settings.LastUpdateCheck;
                desc = Updater.Checking ? L.T("upd.checking")
                     : Updater.CheckError != null ? L.T("upd.checkfail")
                     : t > 0 ? L.F("upd.current.desc", Program.Version, new DateTime(t, DateTimeKind.Utc).ToLocalTime().ToString("g", L.Culture))
                     : L.F("upd.version", Program.Version);
                btn = L.T("upd.check");
            }
            updRow.Title = title;
            updButton.Text = btn;
            updButton.Primary = avail;
            updButton.Enabled = !Updater.Installing && !Updater.Checking;
            updButton.Width = updButton.PreferredW();
            updRow.SetDesc(desc);
            updRow.PerformLayout();
            updButton.Invalidate();
        }

        // The license texts (THIRD-PARTY-NOTICES.md) are built into the exe: written next to the settings and opened.
        static void OpenNotices()
        {
            try
            {
                string text;
                using (var st = typeof(Dashboard).Assembly.GetManifestResourceStream("notices.txt"))
                using (var r = new StreamReader(st, System.Text.Encoding.UTF8)) text = r.ReadToEnd();
                Directory.CreateDirectory(Log.Dir);
                string file = Path.Combine(Log.Dir, "THIRD-PARTY-NOTICES.txt");
                File.WriteAllText(file, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), System.Text.Encoding.UTF8);
                Process.Start(file);
            }
            catch (Exception ex) { Log.Write("Notices: " + ex.Message); }
        }

        void UpdateStats()
        {
            if (statsRow == null) return;
            try
            {
                var p = Process.GetCurrentProcess();
                p.Refresh();
                var cpu = p.TotalProcessorTime;
                double pct = 0;
                if (lastCpuAt != DateTime.MinValue)
                {
                    double wall = (DateTime.UtcNow - lastCpuAt).TotalMilliseconds;
                    if (wall > 0) pct = (cpu - lastCpu).TotalMilliseconds / wall / Environment.ProcessorCount * 100.0;
                }
                lastCpu = cpu;
                lastCpuAt = DateTime.UtcNow;
                statsRow.SetDesc(L.F("about.res.desc", L.Num(p.WorkingSet64 / 1048576.0, "0.0"), L.Num(pct, "0.0"), p.Threads.Count));
            }
            catch { }
        }
    }
}
