using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Arctery
{
    // ================================================================== quick overview (click on the bar)

    class Flyout : Form
    {
        readonly TrayApp app;
        readonly List<DeviceCard> list = new List<DeviceCard>();
        readonly System.Windows.Forms.Timer anim;
        readonly System.Windows.Forms.Timer fade;
        readonly DateTime shownAt = DateTime.Now;
        static readonly int FadeDelay = Math.Max(120, Math.Min(SystemInformation.DoubleClickTime / 2, 220));

        public Flyout(TrayApp app, Rectangle anchor)
        {
            this.app = app;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Bg;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;

            int w = Theme.P(380), pad = Theme.P(14);
            var header = new FlyoutHeader();
            header.SetBounds(0, 0, w, Theme.P(56));
            Controls.Add(header);
            var gear = new FlatButton(L.T("fly.settings"), false, "lucide:settings");
            gear.Surface = Theme.Bg;
            gear.Location = new Point(w - pad - gear.Width, Theme.P(12));
            gear.Click += (s, e) => app.OpenSettings(null);
            header.Controls.Add(gear);

            int y = Theme.P(58);
            var devs = app.ShownDevices(app.LastSnapshot);
            foreach (var d in devs)
            {
                var c = new DeviceCard(d.Key, true);
                c.State = d;
                string key = d.Key;
                c.Picked += (s, e) => app.OpenSettings(key);
                c.SetBounds(pad, y, w - 2 * pad, c.Height);
                Controls.Add(c);
                list.Add(c);
                y += c.Height + Theme.P(8);
            }
            if (devs.Count == 0)
            {
                var empty = new SettingRow("lucide:bluetooth", L.T("side.none"), L.T("fly.none.desc"), null);
                empty.Surface = Theme.Bg;
                empty.SetBounds(pad, y, w - 2 * pad, empty.Height);
                Controls.Add(empty);
                y += empty.Height + Theme.P(8);
            }
            ClientSize = new Size(w, y - Theme.P(8) + pad);

            // above the taskbar, next to the battery bar (or the cursor)
            Point at = anchor.Width > 0 ? new Point(anchor.Left + anchor.Width / 2, anchor.Top) : Cursor.Position;
            var wa = Screen.FromPoint(at).WorkingArea;
            int x = Math.Max(wa.Left + Theme.P(12), Math.Min(at.X - Width / 2, wa.Right - Width - Theme.P(12)));
            Location = new Point(x, wa.Bottom - Height - Theme.P(12));

            // smooth appearance: the window is painted invisible and fades in over ~0.1 s
            Opacity = 0;
            fade = new System.Windows.Forms.Timer();
            fade.Interval = 15;
            fade.Tick += (s, e) =>
            {
                // for the first ~0.2 s the window stays invisible: if it was a double click it closes without flashing
                if ((DateTime.Now - shownAt).TotalMilliseconds < FadeDelay) return;
                double o = Opacity + 0.25;
                if (o >= 1) { o = 1; fade.Stop(); }
                Opacity = o;
            };

            anim = new System.Windows.Forms.Timer();
            anim.Interval = 66;
            anim.Tick += (s, e) =>
            {
                foreach (var c in list) if (c.Animating) c.Invalidate();
                // a click outside the window — close it (even if Windows did not give the window focus)
                if ((DateTime.Now - shownAt).TotalMilliseconds > 500 && Control.MouseButtons != MouseButtons.None && !Bounds.Contains(Cursor.Position))
                    Close();
            };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Refresh();
            fade.Start();
            anim.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                anim.Stop();
                anim.Dispose();
                fade.Stop();
                fade.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                cp.ExStyle |= 0x80;       // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(Handle, Theme.Bg, true);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            // right after opening, the taskbar is still finishing the click and takes focus — not a reason to close.
            // Do not grab the focus back: the window is topmost anyway and closes on an outside click or Esc.
            if ((DateTime.Now - shownAt).TotalMilliseconds < 700) return;
            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Border)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            anim.Stop();
            fade.Stop();
            base.OnFormClosed(e);
        }

        public void DataChanged()
        {
            foreach (var c in list)
            {
                c.State = app.LastSnapshot.FirstOrDefault(x => x.Key == c.Key);
                c.Invalidate();
            }
        }

        class FlyoutHeader : DarkControl
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                Theme.DrawText(g, L.T("nav.devices"), Theme.DisplayFont(14f, true), Theme.Text, new Rectangle(Theme.P(18), Theme.P(14), Width, Theme.P(28)), TextFormatFlags.Default);
            }
        }
    }
}
