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

            // above the taskbar, next to the battery bar (or the cursor); below it when the taskbar is at the top
            Point at = anchor.Width > 0 ? new Point(anchor.Left + anchor.Width / 2, anchor.Top) : Cursor.Position;
            var scr = Screen.FromPoint(at);
            Rectangle wa = scr.WorkingArea, sb = scr.Bounds;

            // the cards scroll under the header when there are more than the screen holds; 1 px in from the
            // edges, so the window's border stays visible
            int top = Theme.P(58);
            var stack = new StackPanel();
            stack.Padding = new Padding(pad - 1, 0, pad - 1, pad - 1);
            stack.Spacing = Theme.P(8);
            int h = 0;
            var devs = app.ShownDevices(app.LastSnapshot);
            foreach (var d in devs)
            {
                var c = new DeviceCard(d.Key, true);
                c.State = d;
                string key = d.Key;
                c.Picked += (s, e) => app.OpenSettings(key);
                stack.Controls.Add(c);
                list.Add(c);
                h += c.Height + stack.Spacing;
            }
            if (devs.Count == 0)
            {
                var empty = new SettingRow("lucide:bluetooth", L.T("side.none"), L.T("fly.none.desc"), null);
                empty.Surface = Theme.Bg;
                empty.Width = w - 2 * pad;   // its height follows the width (a long description wraps)
                stack.Controls.Add(empty);
                h += empty.Height + stack.Spacing;
            }
            h = h - stack.Spacing + pad - 1;
            h = Math.Max(Theme.P(60), Math.Min(h, wa.Height - Theme.P(24) - top - 1));
            stack.SetBounds(1, top, w - 2, h);
            Controls.Add(stack);
            ClientSize = new Size(w, top + h + 1);

            int x = Math.Max(wa.Left + Theme.P(12), Math.Min(at.X - Width / 2, wa.Right - Width - Theme.P(12)));
            // not the cursor's height: the tray icon can be opened from the keyboard with the mouse anywhere
            bool atTop = anchor.Width > 0 ? anchor.Top < sb.Top + sb.Height / 2 : wa.Top > sb.Top && wa.Bottom >= sb.Bottom;
            int y = atTop ? wa.Top + Theme.P(12) : Math.Max(wa.Top + Theme.P(12), wa.Bottom - Height - Theme.P(12));
            Location = new Point(x, y);

            // smooth appearance: the window is painted invisible and fades in over ~0.1 s
            Opacity = 0;
            fade = new System.Windows.Forms.Timer();
            fade.Interval = 15;
            fade.Tick += (s, e) =>
            {
                // for the first ~0.2 s the window stays invisible: if it was a double click it closes without flashing
                if ((DateTime.Now - shownAt).TotalMilliseconds < FadeDelay || TrayApp.Shooting) return;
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

        protected override bool ShowWithoutActivation { get { return TrayApp.Shooting; } }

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
