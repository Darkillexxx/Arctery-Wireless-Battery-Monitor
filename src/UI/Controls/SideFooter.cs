using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Arctery
{
    // The update button at the bottom left of the settings window, on every page. A single round icon:
    // grey arrows when there is nothing new (hover: "Check for updates"; a click checks and says the result),
    // green with an arrow when a new version is out (hover: "Click to update to 4.3.4"; a click installs it).
    class SideFooter : DarkControl
    {
        static readonly Color Green = Color.FromArgb(35, 165, 90);
        bool manual;            // the person clicked "check": the result is said
        string note;            // that result, shown in the tooltip for a few seconds
        DateTime noteUntil;
        readonly Timer spin = new Timer();
        readonly ToolTip tip = new ToolTip();

        public SideFooter()
        {
            Focusable(AccessibleRole.PushButton);
            BackColor = Theme.Side;
            Surface = Theme.Side;
            Cursor = Cursors.Hand;
            spin.Interval = 40;
            spin.Tick += (s, e) =>
            {
                if (!Busy && (note == null || DateTime.Now > noteUntil)) { spin.Stop(); note = null; }
                Invalidate();
            };
            // a dark tooltip in the app's style
            tip.OwnerDraw = true;
            tip.InitialDelay = 250;
            tip.ReshowDelay = 100;
            tip.Popup += (s, e) =>
            {
                var sz = Theme.Measure(tip.GetToolTip(this), Theme.UiFont(9f, false));
                e.ToolTipSize = new Size(sz.Width + Theme.P(20), sz.Height + Theme.P(12));
            };
            tip.Draw += (s, e) =>
            {
                var g = e.Graphics;
                using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, e.Bounds);
                using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                Theme.DrawText(g, e.ToolTipText, Theme.UiFont(9f, false), Theme.Text, e.Bounds,
                               TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            Refresh2();
        }

        static bool Busy { get { return Updater.Checking || Updater.Installing; } }

        string TipText()
        {
            if (Updater.Installing) return L.T("upd.installing");
            if (Updater.Latest != null) return L.F("upd.tip.update", Updater.Latest);
            if (manual) return L.T("upd.checking");
            if (note != null && DateTime.Now < noteUntil) return note;
            return L.T("upd.auto");   // "Check for updates"
        }

        // the updater changed something (called on the window's thread)
        public void Refresh2()
        {
            bool said = false;
            if (manual && !Updater.Checking)
            {
                manual = false;
                if (Updater.Latest == null)
                {
                    note = Updater.CheckError != null ? L.T("upd.nonet") : L.T("upd.current");
                    noteUntil = DateTime.Now.AddSeconds(4);
                }
                said = true;
            }
            if (Busy || note != null) spin.Start();
            string t = TipText();
            AccessibleName = t;
            if (tip.GetToolTip(this) != t) tip.SetToolTip(this, t);
            // the result of a click is shown right away, without moving the mouse
            if (said && IsHandleCreated && Visible) tip.Show(t, this, Width + Theme.P(6), (Height - Theme.P(28)) / 2, 3500);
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
            if (disposing) { spin.Dispose(); tip.Dispose(); }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Side);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool avail = Updater.Latest != null && !Updater.Installing;
            var c = new RectangleF(1, 1, Width - 2, Height - 2);
            if (avail)
                using (var b = new SolidBrush(hover ? Theme.Mix(Green, Color.White, 0.12f) : Green)) g.FillEllipse(b, c);
            else if (hover || Focused)
                using (var b = new SolidBrush(Theme.Card)) g.FillEllipse(b, c);

            float s = Theme.P(18);
            var box = new RectangleF((Width - s) / 2f, (Height - s) / 2f, s, s);
            if (avail) { IconLib.Draw(g, "lucide:download", box, Color.White); return; }

            var st = g.Save();
            if (Busy)
            {
                // turns while it works
                g.TranslateTransform(Width / 2f, Height / 2f);
                g.RotateTransform(Environment.TickCount % 1000 * 0.36f);
                g.TranslateTransform(-Width / 2f, -Height / 2f);
            }
            bool ok = note != null && DateTime.Now < noteUntil && note == L.T("upd.current");
            IconLib.Draw(g, ok ? "lucide:check" : "lucide:refresh-cw", box, ok ? Green : hover ? Theme.Text : Theme.Text2);
            g.Restore(st);
        }
    }
}
