using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Arctery
{
    // "Check for updates" at the bottom of the sidebar, on every page. It looks like the menu items above it
    // (same icon place, same text), so it reads as one more command:
    //   nothing new      → arrows, "Check for updates"; a click checks, the arrows turn, then "Up to date"
    //   a version is out → green arrow, green "Download latest version"; a click installs it and restarts
    class SideFooter : DarkControl
    {
        static readonly Color Green = Color.FromArgb(45, 190, 105);
        bool manual;            // the person clicked: the result is said for a few seconds
        string note;
        DateTime noteUntil;
        readonly Timer spin = new Timer();

        public SideFooter()
        {
            Height = Theme.P(40);
            Focusable(AccessibleRole.PushButton);
            BackColor = Theme.Side;
            Surface = Theme.Side;
            Cursor = Cursors.Hand;
            spin.Interval = 33;
            spin.Tick += (s, e) =>
            {
                if (!Busy && (note == null || DateTime.Now > noteUntil)) { spin.Stop(); note = null; }
                Invalidate();
            };
        }

        static bool Busy { get { return Updater.Checking || Updater.Installing; } }
        static bool Available { get { return Updater.Latest != null && !Updater.Installing; } }

        string Line()
        {
            if (Updater.Installing) return L.T("upd.installing");
            if (Updater.Latest != null) return L.T("upd.download");
            if (manual) return L.T("upd.checking");
            if (note != null && DateTime.Now < noteUntil) return note;
            return L.T("upd.checkrow");
        }

        // the updater changed something (called on the window's thread)
        public void Refresh2()
        {
            if (manual && !Updater.Checking)
            {
                manual = false;
                if (Updater.Latest == null)
                {
                    note = Updater.CheckError != null ? L.T("upd.nonet") : L.T("upd.uptodate");
                    noteUntil = DateTime.Now.AddSeconds(4);
                }
            }
            if (Busy || manual || note != null) spin.Start();
            AccessibleName = Line();
            AccessibleDescription = Updater.Latest != null ? L.F("upd.tip.update", Updater.Latest) : null;
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Updater.Installing) return;
            if (Updater.Latest != null)
                Updater.Install(err => { var a = TrayApp.Instance; if (a != null && IsHandleCreated) BeginInvoke((Action)(() => a.UpdateFailed())); });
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
            var g = Prep(e);
            bool avail = Available;
            // the same geometry as NavItem: highlight, icon at 24, text at 54
            var r = new RectangleF(Theme.P(10), 1, Width - Theme.P(20), Height - 2);
            if (avail) FillRound(g, r, Theme.P(8), Color.FromArgb(hover ? 52 : 34, Green), Color.Empty);
            else if (hover) FillRound(g, r, Theme.P(8), Theme.Card, Color.Empty);

            Color c = avail ? Green : hover ? Theme.Text : Theme.Text2;
            float s = Theme.P(18);
            var box = new RectangleF(Theme.P(24), (Height - s) / 2f, s, s);
            var st = g.Save();
            if (Busy || manual)
            {
                // the two arrows turn while it checks or installs
                float cx = box.X + s / 2f, cy = box.Y + s / 2f;
                g.TranslateTransform(cx, cy);
                g.RotateTransform(Environment.TickCount % 900 * 0.4f);
                g.TranslateTransform(-cx, -cy);
            }
            IconLib.Draw(g, avail ? "lucide:download" : "lucide:refresh-cw", box, c);
            g.Restore(st);

            Theme.DrawText(g, Line(), Theme.UiFont(10f, avail), c, new Rectangle(Theme.P(54), 0, Width - Theme.P(60), Height),
                           TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}
