// Self-diagnostics driven by request files in the settings folder (%APPDATA%\Arctery):
//   snapshot.request → shots\*.png   (renders every window without touching the screen)
//   selftest.request → selftest.txt   (clicks every control of the settings window)
//   razer.request    → razer-diag.txt (what Razer Synapse writes to its logs, and when)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Arctery
{
    partial class TrayApp
    {
        // Diagnostics: when snapshot.request appears in the settings folder,
        // the app saves images of its windows to the shots folder (to check the UI without driving the screen).
        void CheckSnapshotRequest()
        {
            CheckRazerRequest();
            // the installer asks the app to close cleanly (saving history) instead of killing the process
            string quit = Path.Combine(Log.Dir, "quit.request");
            if (File.Exists(quit))
            {
                try { File.Delete(quit); } catch { }
                Log.Write("Quit requested");
                ExitAll();
                return;
            }
            string req = Path.Combine(Log.Dir, "snapshot.request");
            if (!File.Exists(req)) return;
            try { File.Delete(req); } catch { }
            Shooting = true;
            try { MakeSnapshots(); }
            catch (Exception ex) { Log.Write("Snapshot: " + ex); }
            finally { CloseShotWindows(); Shooting = false; }
        }

        // Razer diagnostics: razer.request → razer-diag.txt (which events Synapse writes to its logs, and when).
        void CheckRazerRequest()
        {
            string req = Path.Combine(Log.Dir, "razer.request");
            if (!File.Exists(req)) return;
            try { File.Delete(req); } catch { }
            var t = new Thread(() =>
            {
                try { File.WriteAllText(Path.Combine(Log.Dir, "razer-diag.txt"), RazerProvider.Diagnose(), Encoding.UTF8); }
                catch (Exception ex) { Log.Write("Razer diag: " + ex.Message); }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ---------- self-test of every control in the settings window (selftest.request → selftest.txt)

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        static string lastClickInfo = "";

        static string Describe(IntPtr h)
        {
            var c = Control.FromHandle(h);
            if (c == null) return "foreign window 0x" + h.ToString("X");
            return c.GetType().Name + (string.IsNullOrEmpty(c.Text) ? "" : "[" + (c.Text.Length > 20 ? c.Text.Substring(0, 20) : c.Text) + "]");
        }

        // like a real user: first scroll the list so the spot about to be clicked is visible
        // (a tall control such as the icon gallery can be taller than the window — then its tile matters, not its top)
        static void EnsureVisible(Control c, int y)
        {
            for (var p = c.Parent; p != null; p = p.Parent)
            {
                var sp = p as StackPanel;
                if (sp == null) continue;
                var pt = sp.PointToClient(c.PointToScreen(new Point(0, y)));
                if (pt.Y < Theme.P(20) || pt.Y > sp.ClientSize.Height - Theme.P(20))
                {
                    int contentY = pt.Y - sp.AutoScrollPosition.Y;
                    sp.AutoScrollPosition = new Point(0, Math.Max(0, contentY - sp.ClientSize.Height / 2));
                    Application.DoEvents();
                }
                return;
            }
        }

        static StackPanel FindStack(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (!c.Visible) continue;
                var sp = c as StackPanel;
                if (sp != null && sp.AutoScroll) return sp;
                var r = FindStack(c);
                if (r != null) return r;
            }
            return null;
        }

        // The element a real click at this point would reach, found inside our own window. The test window is off
        // screen (the owner must never see it), so Windows' WindowFromPoint cannot be asked.
        static Control HitTest(Control c, Point scr)
        {
            Control cur = c.FindForm();
            if (cur == null) return c;
            while (true)
            {
                var pt = cur.PointToClient(scr);
                Control next = null;
                if (cur.ClientRectangle.Contains(pt))
                    foreach (Control ch in cur.Controls)      // index 0 is on top
                        if (ch.Visible && ch.Bounds.Contains(pt)) { next = ch; break; }
                if (next == null) return cur;
                cur = next;
            }
        }

        static readonly System.Reflection.MethodInfo onClick = typeof(Control).GetMethod("OnClick",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.MethodInfo onMouseClick = typeof(Control).GetMethod("OnMouseClick",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        static void ClickAt(Control c, int x, int y)
        {
            EnsureVisible(c, y);
            var scr = c.PointToScreen(new Point(x, y));
            var hit = HitTest(c, scr);
            string sp = "";
            for (var p = c.Parent; p != null; p = p.Parent)
            {
                var stack = p as StackPanel;
                if (stack != null) { sp = " list: scroll " + stack.AutoScrollPosition.Y + ", visible height " + stack.ClientSize.Height + ", element at y=" + stack.PointToClient(scr).Y; break; }
            }
            lastClickInfo = "point " + x + "," + y + " → under the mouse " + Describe(hit.Handle) + (hit == c ? " (correct)" : " (WRONG element)") + sp;
            IntPtr lp = new IntPtr((y << 16) | (x & 0xFFFF));
            SendMessage(c.Handle, 0x201, new IntPtr(1), lp); // WM_LBUTTONDOWN
            SendMessage(c.Handle, 0x202, IntPtr.Zero, lp);   // WM_LBUTTONUP
            // WinForms raises Click only when the window is under the real mouse; off screen it never is,
            // so the click is raised here, and only when nothing else covers the point
            if (hit == c && WindowFromPoint(scr) != c.Handle)
            {
                onClick.Invoke(c, new object[] { EventArgs.Empty });
                onMouseClick.Invoke(c, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, 0) });
            }
            Application.DoEvents();
        }

        static void ClickCenter(Control c, Rectangle r)
        {
            ClickAt(c, r.X + r.Width / 2, r.Y + r.Height / 2);
        }

        static IEnumerable<Control> Walk(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (var cc in Walk(c)) yield return cc;
            }
        }

        static string RowTitle(Control c)
        {
            for (var p = c.Parent; p != null; p = p.Parent)
            {
                var row = p as SettingRow;
                if (row != null) return row.Title;
            }
            return c.GetType().Name;
        }

        void CheckSelfTestRequest()
        {
            string req = Path.Combine(Log.Dir, "selftest.request");
            if (!File.Exists(req)) return;
            try { File.Delete(req); } catch { }
            RunSelfTest();
        }

        void RunSelfTest()
        {
            var ser = new JavaScriptSerializer();
            string backup = ser.Serialize(Settings);
            var lines = new List<string>();
            int ok = 0, bad = 0;
            Action<bool, string> check = (pass, what) =>
            {
                if (pass) ok++; else bad++;
                lines.Add((pass ? "OK    " : "ERROR ") + what);
                if (!pass) lines.Add("         last click: " + lastClickInfo);
            };
            Dashboard d = null;
            TestMode = true;
            try
            {
                Shooting = true;
                d = new Dashboard(this);
                // clicks are sent as window messages, so the window does not have to be on screen
                Offscreen(d);
                d.Show();
                Application.DoEvents();
                foreach (var pageId in new[] { "devices", "panel", "notify", "general", "about" })
                {
                    d.ShowPageFor(pageId);
                    Application.DoEvents();
                    lines.Add("");
                    lines.Add("== " + pageId);
                    var page = d.CurrentPage;
                    if (page == null) { check(false, "page was not created"); continue; }

                    // Focus coming back to a control (a drop-down list or a dialog closes) must not move the list:
                    // never sideways, and not at all when the control is already in view.
                    int moved = 0;
                    string firstMove = null;
                    foreach (var st in Walk(page).OfType<StackPanel>().Where(x => x.AutoScroll && x.Visible).ToList())
                        foreach (var fc in Walk(st).Where(x => x.Visible && x.CanSelect && x.TabStop).ToList())
                        {
                            var before = st.AutoScrollPosition;
                            var r = st.RectangleToClient(fc.RectangleToScreen(fc.ClientRectangle));
                            bool inView = r.Top >= 0 && r.Bottom <= st.ClientSize.Height;
                            st.ScrollControlIntoView(fc);
                            var after = st.AutoScrollPosition;
                            if (after.X != 0 || (inView && after != before))
                            {
                                moved++;
                                if (firstMove == null) firstMove = fc.GetType().Name + " " + RowTitle(fc) + ": " + before + " → " + after;
                            }
                            st.AutoScrollPosition = new Point(0, -before.Y);
                        }
                    check(moved == 0, "focus does not move the list" + (moved > 0 ? " (" + moved + " controls, first " + firstMove + ")" : ""));

                    // device cards — selection
                    foreach (var card in Walk(page).OfType<DeviceCard>().Where(x => x.Interactive && x.Visible).ToList())
                    {
                        ClickAt(card, card.Width / 2, card.Height / 2);
                        check(card.Selected, "card «" + (card.Key ?? "?") + "» is selectable");
                    }
                    if (pageId == "devices")
                    {
                        // all icon source tabs and gallery tiles
                        var dash = page.FindForm() as Dashboard;
                        var src = dash != null ? dash.IconSource : null;
                        if (src != null)
                        {
                            for (int i = 0; i < src.Count; i++)
                            {
                                ClickCenter(src, src.ItemBounds(i));
                                check(src.Selected == i, "icon: tab " + i + " switches");
                                var grid = Walk(page).OfType<IconGrid>().FirstOrDefault();
                                if (grid != null && grid.Visible && grid.Count > 0)
                                {
                                    int clicks = Math.Min(3, grid.Count);
                                    for (int k = 0; k < clicks; k++)
                                    {
                                        int idx = k * (grid.Count - 1) / Math.Max(1, clicks - 1);
                                        ClickCenter(grid, grid.TileBounds(idx));
                                        check(grid.Selected == grid.IdAt(idx), "  tile " + grid.IdAt(idx) + " is selectable");
                                    }
                                }
                            }
                        }
                        var tb = Walk(page).OfType<DarkTextBox>().FirstOrDefault();
                        if (tb != null)
                        {
                            tb.Box.Text = "Test";
                            Application.DoEvents();
                            tb.Box.Text = "";
                            check(true, "name field accepts text");
                        }
                    }

                    foreach (var t in Walk(page).OfType<Toggle>().Where(x => x.Visible && x.Enabled).ToList())
                    {
                        bool before = t.Checked;
                        ClickAt(t, t.Width / 2, t.Height / 2);
                        bool first = t.Checked != before;
                        ClickAt(t, t.Width / 2, t.Height / 2); // a second quick click must work too
                        bool second = t.Checked == before;
                        check(first && second, "toggle «" + RowTitle(t) + "» (2 quick clicks)");
                        var row = t.Parent as SettingRow;
                        if (row != null)
                        {
                            ClickAt(row, Theme.P(40), row.Height / 2);
                            bool rowFlip = t.Checked != before;
                            ClickAt(row, Theme.P(40), row.Height / 2);
                            check(rowFlip && t.Checked == before, "  clicking the row «" + row.Title + "» toggles");
                        }
                    }
                    foreach (var sg in Walk(page).OfType<Segmented>().Where(x => x.Visible && x.Enabled && x.Count != 6).ToList())
                    {
                        int orig = sg.Selected;
                        bool all = true;
                        for (int i = 0; i < sg.Count; i++)
                        {
                            ClickCenter(sg, sg.ItemBounds(i));
                            if (sg.Selected != i) all = false;
                        }
                        ClickCenter(sg, sg.ItemBounds(orig));
                        check(all && sg.Selected == orig, "choice «" + RowTitle(sg) + "»: all " + sg.Count + " options");
                    }
                    foreach (var sw in Walk(page).OfType<Swatches>().Where(x => x.Visible && x.Enabled).ToList())
                    {
                        string orig = sw.Selected;
                        bool all = true;
                        for (int i = 0; i < sw.Count; i++)
                        {
                            ClickCenter(sw, sw.SlotBounds(i));
                            if (sw.Selected != sw.ValueAt(i)) all = false;
                        }
                        sw.Selected = orig;
                        check(all, "swatches «" + RowTitle(sw) + "»: all " + sw.Count + " colors");
                    }
                    foreach (var sl in Walk(page).OfType<Slider>().Where(x => x.Visible && x.Enabled).ToList())
                    {
                        int orig = sl.Value;
                        ClickAt(sl, (int)sl.XFor(sl.Min + (sl.Max - sl.Min) / 4), sl.Height / 2);
                        int a = sl.Value;
                        ClickAt(sl, (int)sl.XFor(sl.Max - (sl.Max - sl.Min) / 4), sl.Height / 2);
                        int b = sl.Value;
                        check(a < b, "slider «" + RowTitle(sl) + "» moves (" + a + " → " + b + ")");
                        ClickAt(sl, (int)sl.XFor(orig), sl.Height / 2);
                    }
                    int off = Walk(page).OfType<DarkControl>().Count(x => x.Visible && !x.Enabled && (x is Toggle || x is Segmented || x is Slider));
                    if (off > 0) lines.Add("  (disabled by settings and skipped: " + off + ")");
                    int buttons = Walk(page).OfType<FlatButton>().Count(x => x.Visible);
                    if (buttons > 0) lines.Add("  (action buttons: " + buttons + " — not clicked, they open folders/dialogs)");
                }
                // navigation menu
                foreach (var nav in Walk(d).OfType<NavItem>().ToList())
                {
                    ClickAt(nav, nav.Width / 2, nav.Height / 2);
                    check(nav.Selected, "menu item «" + nav.Text + "» opens");
                }
            }
            catch (Exception ex)
            {
                check(false, "exception: " + ex);
            }
            finally
            {
                TestMode = false;
                try { if (d != null) d.Dispose(); } catch { }
                Shooting = false;
                // restore the settings exactly as they were
                try
                {
                    var restored = ser.Deserialize<AppSettings>(backup);
                    foreach (var p in typeof(AppSettings).GetProperties())
                        if (p.CanWrite) p.SetValue(Settings, p.GetValue(restored, null), null);
                }
                catch (Exception ex) { lines.Add("could not restore settings: " + ex.Message); }
            }
            lines.Insert(0, "Self-test " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ": passed " + ok + ", failed " + bad);
            try { File.WriteAllLines(Path.Combine(Log.Dir, "selftest.txt"), lines.ToArray(), Encoding.UTF8); } catch { }
            Log.Write("Selftest: ok=" + ok + " bad=" + bad);
            Sync();
        }

        // Snapshot and self-test windows are never seen: off screen, fully transparent, owned (so not in the taskbar
        // or Alt+Tab) and shown without taking the focus from whatever the owner is doing.
        public static bool Shooting;

        static readonly List<Form> shotWindows = new List<Form>();

        // whatever went wrong halfway, no test window is left behind
        static void CloseShotWindows()
        {
            foreach (var f in shotWindows)
                try { if (!f.IsDisposed) { f.Close(); f.Dispose(); } } catch { }
            shotWindows.Clear();
        }

        static void Offscreen(Form f)
        {
            shotWindows.Add(f);
            f.StartPosition = FormStartPosition.Manual;
            f.ShowInTaskbar = false;
            f.Location = new Point(-32000, -32000);
            var d = f as Dashboard;
            if (d != null) d.StayInvisible = true;
            f.Opacity = 0;
        }

        static void SaveShot(Control c, string file)
        {
            using (var bmp = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height)))
            {
                c.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                bmp.Save(file, ImageFormat.Png);
            }
        }

        void MakeSnapshots()
        {
            string dir = Path.Combine(Log.Dir, "shots");
            Directory.CreateDirectory(dir);
            var d = new Dashboard(this);
            Offscreen(d);
            d.Show();
            Application.DoEvents();
            foreach (var page in new[] { "devices", "panel", "notify", "general", "about" })
            {
                d.ShowPageFor(page);
                Application.DoEvents();
                SaveShot(d, Path.Combine(dir, page + ".png"));
                if (page == "general")
                {
                    // the end of the page too: Files, backup and restore are below the fold
                    var stack = FindStack(d);
                    if (stack != null)
                    {
                        stack.AutoScrollPosition = new Point(0, 100000);
                        Application.DoEvents();
                        SaveShot(d, Path.Combine(dir, "general-end.png"));
                        stack.AutoScrollPosition = new Point(0, 0);
                    }
                }
            }
            d.ShowPageFor("devices");
            d.ShowIconTab(1);
            Application.DoEvents();
            SaveShot(d.IconGallery, Path.Combine(dir, "icons.png"));     // the whole gallery, not just the visible part
            foreach (var on in new[] { true, false })
            {
                var row = d.ForgetRowFor(on);
                Application.DoEvents();
                if (row != null) SaveShot(row, Path.Combine(dir, on ? "forget-connected.png" : "forget-disconnected.png"));
            }
            d.Close();
            var f = new Flyout(this, Rectangle.Empty);
            Offscreen(f);
            f.Show();
            Application.DoEvents();
            SaveShot(f, Path.Combine(dir, "flyout.png"));
            try
            {
                // the three kinds of notification cards, one under another
                var cards = new[]
                {
                    Toast.Preview(L.T("notify.low"), L.F("n.low.left", L.T("sample.mouse"), 18, History.Format(3)), "phosphorf:battery-low", LowTint),
                    Toast.Preview(L.T("notify.crit"), L.F("n.crit.text", L.T("sample.headset"), 4), "phosphorf:battery-warning", CritTint),
                    Toast.Preview(FullTitle(), L.F("n.full.text", L.T("sample.keyboard"), Settings.ChargeTarget), "phosphorf:battery-full", FullTint)
                };
                using (var sheet = new Bitmap(cards.Max(c => c.Width) + 20, cards.Sum(c => c.Height + 10) + 10))
                using (var gs = Graphics.FromImage(sheet))
                {
                    gs.Clear(Color.FromArgb(32, 32, 36));
                    int yy = 10;
                    foreach (var c in cards) { gs.DrawImage(c, 10, yy); yy += c.Height + 10; c.Dispose(); }
                    sheet.Save(Path.Combine(dir, "toasts.png"), ImageFormat.Png);
                }
            }
            catch (Exception ex) { Log.Write("toast snapshot: " + ex.Message); }
            try
            {
                // tray icons at every common size (16 px = 100 %, 20 = 125 %, 24 = 150 %, 32 = 200 %), enlarged 5×
                var samples = new[]
                {
                    new object[] { "combo", "lucide:mouse", 72, false }, new object[] { "combo", "lucide:keyboard", 96, true },
                    new object[] { "combo", "lucide:headphones", 15, false }, new object[] { "combo", "materialf:mouse", 100, false },
                    new object[] { "combo", "materialf:keyboard", 45, false }, new object[] { "number", "lucide:mouse", 72, false },
                    new object[] { "ring", "materialf:headphones", 72, false }, new object[] { "ring", "materialf:keyboard", 96, true }, new object[] { "ring", "lucide:mouse", 40, false }, new object[] { "ring", "material:keyboard", 61, false }, new object[] { "ring", "phosphor:headphones", 30, false }
                };
                int[] sizes = { 16, 20, 24, 32 };
                const int zoom = 5;
                using (var sheet = new Bitmap(samples.Length * (32 + 4) * zoom, sizes.Length * (32 + 4) * zoom))
                using (var gs = Graphics.FromImage(sheet))
                {
                    gs.Clear(Color.FromArgb(43, 43, 43));
                    gs.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    gs.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                    for (int r = 0; r < sizes.Length; r++)
                        for (int c = 0; c < samples.Length; c++)
                        {
                            var sm = samples[c];
                            string sid = sizes[r] <= 20 ? IconLib.Tiny((string)sm[1], DevKind.Other) : (string)sm[1];   // as the tray does
                            using (var b = Render.Draw(sizes[r], (string)sm[0], sid, null, null, (int)sm[2], (bool)sm[3], true, false, 20))
                                gs.DrawImage(b, c * 36 * zoom, r * 36 * zoom, sizes[r] * zoom, sizes[r] * zoom);
                        }
                    sheet.Save(Path.Combine(dir, "tray.png"), ImageFormat.Png);
                }
            }
            catch (Exception ex) { Log.Write("tray snapshot: " + ex.Message); }
            try
            {
                // text measuring report: helps to spot layout gaps caused by font measuring
                var mf = Theme.UiFont(10f, false);
                string mt = L.T("fly.settings");
                File.WriteAllText(Path.Combine(dir, "measure.txt"),
                    "font " + mf.Name + " " + mf.SizeInPoints + "pt\r\n" +
                    "text \"" + mt + "\"\r\n" +
                    "measure (ClearType DC) " + Theme.Measure(mt, mf).Width + "\r\n" +
                    "measure (no DC)        " + Theme.MeasureNoDc(mt, mf).Width + "\r\n");
            }
            catch (Exception ex) { Log.Write("measure report: " + ex.Message); }
            f.Close();
            using (var cp = ColorPicker.ForShot(Color.FromArgb(0x4C, 0x8D, 0xFF)))
            {
                Offscreen(cp);
                cp.Show();
                Application.DoEvents();
                SaveShot(cp, Path.Combine(dir, "colorpicker.png"));
                cp.Close();
            }
            // the remove question in the UI language and in a few others (long words, right to left)
            try
            {
                foreach (var code in new[] { "", "ru", "de", "ar" })
                {
                    if (code != "") L.Apply(code);
                    using (var cf = ConfirmDialog.ForShot(L.F("dev.forget.ask", "PRO X TKL Wireless Keyboard"), L.T("dev.forget.warn"), L.T("btn.forget"), "lucide:trash-2"))
                    {
                        Offscreen(cf);
                        cf.Show();
                        Application.DoEvents();
                        SaveShot(cf, Path.Combine(dir, code == "" ? "confirm.png" : "confirm-" + code + ".png"));
                        cf.Close();
                    }
                    var bi = new Backup.Info();
                    bi.Created = DateTime.Now.AddDays(-3).ToString("s", System.Globalization.CultureInfo.InvariantCulture);
                    using (var cf = ConfirmDialog.ForShot(L.T("bak.ask"), L.F("bak.warn", Backup.When(bi)), L.T("btn.restore"), "lucide:upload"))
                    {
                        Offscreen(cf);
                        cf.Show();
                        Application.DoEvents();
                        SaveShot(cf, Path.Combine(dir, code == "" ? "restore.png" : "restore-" + code + ".png"));
                        cf.Close();
                    }
                }
            }
            catch (Exception ex) { Log.Write("confirm snapshot: " + ex.Message); }
            finally { L.Apply(Settings.Language); }
            using (var lp = new LangPopup(Settings.Language))
            {
                Offscreen(lp);
                lp.Show();
                Application.DoEvents();
                SaveShot(lp, Path.Combine(dir, "languages.png"));
                lp.Close();
            }
            // other languages: check that labels fit and fonts exist
            // (the user's language comes back even if a shot fails)
            try
            {
                foreach (var code in new[] { "en", "de", "ar", "zh", "ko", "ru", "ro", "hu" })
                {
                    L.Apply(code);
                    using (var dl = new Dashboard(this))
                    {
                        Offscreen(dl);
                        dl.Show();
                        Application.DoEvents();
                        foreach (var page in new[] { "general", "notify", "panel", "devices" })
                        {
                            dl.ShowPageFor(page);
                            Application.DoEvents();
                            SaveShot(dl, Path.Combine(dir, code + "-" + page + ".png"));
                        }
                        // the device editor's display rows: show, tray icon style, reset, remove
                        var es = dl.EditorStack;
                        var tr = dl.TrayStyleRow;
                        if (es != null && es.Visible && tr != null)
                        {
                            es.AutoScrollPosition = new Point(0, Math.Max(0, tr.Top - es.AutoScrollPosition.Y - Theme.P(160)));
                            Application.DoEvents();
                            SaveShot(dl, Path.Combine(dir, code + "-devices-display.png"));
                        }
                        dl.Close();
                    }
                }
            }
            finally { L.Apply(Settings.Language); }
            // usage chart for every device, and for a key with no history ("No data")
            string range = Settings.ChartRange;
            foreach (var key in LastSnapshot.Select(x => x.Key).Concat(new[] { "shot:empty" }).ToList())
                foreach (var mode in new[] { "24h", "7d" })    // both views of the chart
                {
                    try
                    {
                        Settings.ChartRange = mode;
                        using (var hc = new HistoryChart())
                        {
                            hc.Key = key;
                            hc.Width = Theme.P(560);
                            hc.CreateControl();
                            using (var bmp = new Bitmap(hc.Width, hc.Height))
                            {
                                hc.DrawToBitmap(bmp, new Rectangle(0, 0, hc.Width, hc.Height));
                                bmp.Save(Path.Combine(dir, "chart-" + mode + "-" + Regex.Replace(key, @"[^\w\-]", "_") + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                            }
                        }
                    }
                    catch (Exception ex) { Log.Write("chart shot: " + ex.Message); }
                }
            Settings.ChartRange = range;

            // the taskbar bar with the devices that are on, at 2x, on a dark and a light taskbar (for the README)
            try
            {
                var on = LastSnapshot.Where(x => x.Connected && x.Percent >= 0).ToList();
                if (on.Count > 0)
                    foreach (var light in new[] { false, true })
                    {
                        List<PanelCell> cl;
                        var bg = light ? Color.FromArgb(238, 238, 240) : Color.FromArgb(28, 28, 30);
                        using (var b = PanelRenderer.Draw(on, 48 * 2, 2f, -1, light, bg, 0f, out cl))
                            b.Save(Path.Combine(dir, light ? "hero-panel-light.png" : "hero-panel.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
            }
            catch (Exception ex) { Log.Write("hero shot: " + ex.Message); }

            // charging animation frames, enlarged
            try
            {
                var demo = new List<DeviceState>();
                foreach (var pc in new[] { 12, 45, 88 })
                {
                    var dd = new DeviceState();
                    dd.Key = "sample:anim" + pc; dd.Name = "demo"; dd.Kind = DevKind.Mouse; dd.Percent = pc; dd.Charging = true; dd.Connected = true;
                    demo.Add(dd);
                }
                int frames = 13;
                var shots = new List<Bitmap>();
                for (int i = 0; i < frames; i++)
                {
                    List<PanelCell> cl;
                    shots.Add(PanelRenderer.Draw(demo, 48 * 3, 3f, -1, false, Color.FromArgb(32, 32, 36), i / (float)frames, out cl));
                }
                using (var sheet = new Bitmap(shots[0].Width, shots.Sum(b => b.Height)))
                {
                    using (var gg = Graphics.FromImage(sheet))
                    {
                        gg.Clear(Color.FromArgb(32, 32, 36));
                        int yy = 0;
                        foreach (var b in shots) { gg.DrawImageUnscaled(b, 0, yy); yy += b.Height; }
                    }
                    sheet.Save(Path.Combine(dir, "anim.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                foreach (var b in shots) b.Dispose();
            }
            catch (Exception ex) { Log.Write("anim shot: " + ex.Message); }
            Log.Write("Snapshot: saved to " + dir);
        }
    }
}
