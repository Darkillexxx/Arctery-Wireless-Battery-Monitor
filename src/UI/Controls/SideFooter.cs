using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Arctery
{
    // The bottom of the sidebar, on every page: the update button and a status line.
    // No update: a grey "refresh" icon and "Connected: 3"; a click checks for updates and says the result.
    // An update is out: a green round button with an arrow and "Update to 4.3.2"; a click installs it and restarts.
    class SideFooter : DarkControl
    {
        static readonly Color Green = Color.FromArgb(35, 165, 90);
        public string Status = "";              // "Connected: 3"
        bool manual;                            // the person clicked "check": the result is said for a few seconds
        string note;                            // that result
        DateTime noteUntil;
        readonly Timer spin = new Timer();

        public SideFooter()
        {
            Focusable(AccessibleRole.PushButton);
            BackColor = Theme.Side;
            Cursor = Cursors.Hand;
            spin.Interval = 40;
            spin.Tick += (s, e) =>
            {
                if (!Busy && (note == null || DateTime.Now > noteUntil)) { spin.Stop(); note = null; }
                Invalidate();
            };
        }

        static bool Busy { get { return Updater.Checking || Updater.Installing; } }

        // the updater changed something (called on the window's thread)
        public void Refresh2()
        {
            if (manual && !Updater.Checking)
            {
                manual = false;
                if (Updater.Latest == null)
                {
                    note = Updater.CheckError != null ? L.T("upd.nonet") : L.T("upd.current");
                    noteUntil = DateTime.Now.AddSeconds(4);
                }
            }
            if (Busy || note != null) spin.Start();
            AccessibleName = Line();
            Invalidate();
        }

        string Line()
        {
            if (Updater.Installing) return L.T("upd.installing");
            if (Updater.Latest != null) return L.F("tray.update", Updater.Latest);
            if (manual) return L.T("upd.checking");
            if (note != null && DateTime.Now < noteUntil) return note;
            return Status;
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Updater.Installing) return;
            if (Updater.Latest != null)
            {
                Updater.Install(err => { var a = TrayApp.Instance; if (a != null && IsHandleCreated) BeginInvoke((Action)(() => a.UpdateFailed())); });
            }
            else if (!Updater.Checking)
            {
                manual = true;
                note = null;
                Updater.CheckNow();
            }
            Refresh2();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) spin.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Side);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool avail = Updater.Latest != null && !Updater.Installing;
            if (hover)
                using (var p = Theme.Round(new RectangleF(Theme.P(10), Theme.P(4), Width - Theme.P(20), Height - Theme.P(8)), Theme.P(8)))
                using (var b = new SolidBrush(Theme.Mix(Theme.Side, Theme.Text, 0.06f)))
                    g.FillPath(b, p);

            float d = Theme.P(28);
            var c = new RectangleF(Theme.P(18), (Height - d) / 2f, d, d);
            if (avail)
            {
                using (var b = new SolidBrush(Green)) g.FillEllipse(b, c);
                float s = Theme.P(16);
                IconLib.Draw(g, "lucide:download", new RectangleF(c.X + (d - s) / 2f, c.Y + (d - s) / 2f, s, s), Color.White);
            }
            else
            {
                float s = Theme.P(17);
                var box = new RectangleF(c.X + (d - s) / 2f, c.Y + (d - s) / 2f, s, s);
                var st = g.Save();
                if (Busy)
                {
                    // turns while it works
                    float cx = box.X + s / 2f, cy = box.Y + s / 2f;
                    g.TranslateTransform(cx, cy);
                    g.RotateTransform(Environment.TickCount % 1000 * 0.36f);
                    g.TranslateTransform(-cx, -cy);
                }
                bool ok = note != null && DateTime.Now < noteUntil && note == L.T("upd.current");
                IconLib.Draw(g, ok ? "lucide:check" : "lucide:refresh-cw", box, ok ? Green : hover ? Theme.Text2 : Theme.Text3);
                g.Restore(st);
            }

            string line = Line();
            var tf = avail ? Theme.UiFont(9f, true) : Theme.UiFont(8.5f, false);
            Color tc = avail ? Green : Updater.Installing ? Theme.Text2 : Theme.Text3;
            Theme.DrawText(g, line, tf, tc, new Rectangle((int)(c.Right + Theme.P(10)), 0, Width - (int)c.Right - Theme.P(20), Height),
                           TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}
