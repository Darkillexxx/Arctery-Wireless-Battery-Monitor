using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Arctery
{
    // ------------------------------------------------------------------ the wide bar on the taskbar

    // Tooltip over the bar (the standard ToolTip cannot work with a window inside the taskbar).
    class TipForm : Form
    {
        string text = "";

        public TipForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Card;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // no activation, mouse-transparent, topmost, no taskbar button, with a shadow
                cp.ExStyle |= 0x08000000 | 0x80 | 0x8 | 0x20; // NOACTIVATE | TOOLWINDOW | TOPMOST | TRANSPARENT
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(Handle, Theme.Card, true);
        }

        // Above the taskbar, or below it when the taskbar is at the top of the screen.
        public void ShowAbove(string t, int centerX, int topY, int bottomY)
        {
            if (t != text)
            {
                text = t;
                string[] lines = t.Split('\n');
                int w = 0, h = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    var sz = Theme.Measure(lines[i], i == 0 ? Theme.UiFont(9.5f, true) : Theme.UiFont(9f, false));
                    w = Math.Max(w, sz.Width);
                    h += sz.Height + (i > 0 ? Theme.P(2) : 0);
                }
                Size = new Size(w + Theme.P(26), h + Theme.P(18));
                Invalidate();
            }
            var wa = Screen.FromPoint(new Point(centerX, (topY + bottomY) / 2)).Bounds;
            int x = Math.Max(wa.Left + Theme.P(4), Math.Min(centerX - Width / 2, wa.Right - Width - Theme.P(4)));
            bool atTop = topY - wa.Top < wa.Bottom - bottomY;
            int y = atTop ? bottomY + Theme.P(8) : Math.Max(wa.Top, topY - Height - Theme.P(8));
            var loc = new Point(x, y);
            if (Location != loc) Location = loc;
            if (!Visible) Show();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Card);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit; // same quality Theme.Measure uses
            string[] lines = text.Split('\n');
            int y = Theme.P(9);
            for (int i = 0; i < lines.Length; i++)
            {
                var f = i == 0 ? Theme.UiFont(9.5f, true) : Theme.UiFont(9f, false);
                var sz = Theme.Measure(lines[i], f);
                Theme.DrawText(g, lines[i], f, i == 0 ? Theme.Text : Theme.Text2, new Rectangle(Theme.P(13), y, Width, sz.Height), TextFormatFlags.Default);
                y += sz.Height + Theme.P(2);
            }
            using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
