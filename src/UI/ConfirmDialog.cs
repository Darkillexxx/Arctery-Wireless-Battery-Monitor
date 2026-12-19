// A dark question before an action that cannot be undone. Cancel has the focus, Esc cancels,
// the action button is red and is never the default.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Arctery
{
    class ConfirmDialog : Form
    {
        readonly string title, body, iconId;
        readonly FlatButton yes, no;
        readonly Rectangle titleRect, bodyRect, iconRect;

        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        static Font TitleFont { get { return Theme.UiFont(12f, true); } }
        static Font BodyFont { get { return Theme.UiFont(10f, false); } }

        public static bool Ask(IWin32Window owner, string title, string body, string action, string icon)
        {
            using (var f = new ConfirmDialog(title, body, action, icon))
                return f.ShowDialog(owner) == DialogResult.Yes;
        }

        public static Form ForShot(string title, string body, string action, string icon)
        {
            return new ConfirmDialog(title, body, action, icon);
        }

        ConfirmDialog(string title, string body, string action, string icon)
        {
            this.title = title;
            this.body = body;
            iconId = icon;
            Text = "Arctery";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = BodyFont;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            DoubleBuffered = true;
            RightToLeft = L.IsRtl ? RightToLeft.Yes : RightToLeft.No;
            AccessibleName = title;
            AccessibleDescription = body;
            try { Icon = TrayApp.AppIcon(32); } catch { }

            int pad = Theme.P(24), w = Theme.P(440), ic = Theme.P(40);
            int tx = pad + ic + Theme.P(16), tw = w - tx - pad;
            int th = TextRenderer.MeasureText(title, TitleFont, new Size(tw, int.MaxValue), Wrap).Height;
            int bh = body != null ? TextRenderer.MeasureText(body, BodyFont, new Size(tw, int.MaxValue), Wrap).Height : 0;
            iconRect = new Rectangle(pad, pad, ic, ic);
            titleRect = new Rectangle(tx, pad + Math.Max(0, (ic - th) / 2 - (bh > 0 ? Theme.P(10) : 0)), tw, th);
            bodyRect = new Rectangle(tx, titleRect.Bottom + Theme.P(8), tw, bh);
            if (L.IsRtl)
            {
                // mirrored: the icon on the right, the text to its left
                iconRect.X = w - pad - ic;
                titleRect.X = pad;
                bodyRect.X = pad;
            }

            yes = new FlatButton(action, false, null);
            yes.Danger = true;
            no = new FlatButton(L.T("btn.cancel"), false, null);
            yes.Width = Math.Max(yes.Width, Theme.P(110));
            no.Width = Math.Max(no.Width, Theme.P(110));
            int by = Math.Max(bodyRect.Bottom, iconRect.Bottom) + Theme.P(26);
            ClientSize = new Size(w, by + yes.Height + pad);
            if (L.IsRtl)
            {
                yes.Location = new Point(pad, by);
                no.Location = new Point(yes.Right + Theme.P(10), by);
            }
            else
            {
                yes.Location = new Point(w - pad - yes.Width, by);
                no.Location = new Point(yes.Left - Theme.P(10) - no.Width, by);
            }
            yes.Click += (s, e) => { DialogResult = DialogResult.Yes; };
            no.Click += (s, e) => { DialogResult = DialogResult.No; };
            no.TabIndex = 0;
            yes.TabIndex = 1;
            Controls.Add(no);
            Controls.Add(yes);
            ActiveControl = no;
        }

        // snapshots: shown off screen without taking the focus
        protected override bool ShowWithoutActivation { get { return TrayApp.Shooting; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(Handle, Theme.Bg, true);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            no.Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.No; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var red = TrayApp.CritTint;
            if (iconId != null)
            {
                using (var b = new SolidBrush(Theme.Mix(Theme.Bg, red, 0.18f))) g.FillEllipse(b, iconRect);
                int s = Theme.P(20);
                IconLib.Draw(g, iconId, new RectangleF(iconRect.X + (iconRect.Width - s) / 2f, iconRect.Y + (iconRect.Height - s) / 2f, s, s), red);
            }
            // right-to-left reading order alone does not align the lines: they would start at the far left edge
            var flags = L.IsRtl ? Wrap | TextFormatFlags.Right : Wrap;
            Theme.DrawText(g, title, TitleFont, Theme.Text, titleRect, flags);
            if (body != null) Theme.DrawText(g, body, BodyFont, Theme.Text2, bodyRect, flags);
        }
    }
}
