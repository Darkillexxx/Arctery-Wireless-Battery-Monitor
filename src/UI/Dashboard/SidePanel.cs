using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Arctery
{
    // Sidebar with the logo.
    class SidePanel : Panel
    {
        public int Connected = -1;   // -1: not known yet, the tagline is shown

        public SidePanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Side;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Side);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Logo.Draw(g, new RectangleF(Theme.P(20), Theme.P(24), Theme.P(44), Theme.P(44)));
            Theme.DrawText(g, "Arctery", Theme.DisplayFont(13f, true), Theme.Text, new Rectangle(Theme.P(74), Theme.P(26), Width - Theme.P(80), Theme.P(24)), TextFormatFlags.Default);
            // under the name: how many devices are connected right now, with a green dot (grey when none)
            if (Connected < 0)
                Theme.DrawText(g, L.T("app.sub"), Theme.UiFont(9f, false), Theme.Text2, new Rectangle(Theme.P(74), Theme.P(49), Width - Theme.P(80), Theme.P(18)), TextFormatFlags.EndEllipsis);
            else
            {
                float d = Theme.P(7);
                using (var b = new SolidBrush(Connected > 0 ? Color.FromArgb(45, 190, 105) : Theme.Text3))
                    g.FillEllipse(b, Theme.P(75), Theme.P(49) + (Theme.P(18) - d) / 2f, d, d);
                string t = Connected > 0 ? L.F("side.connected", Connected) : L.T("side.none");
                Theme.DrawText(g, t, Theme.UiFont(9f, false), Theme.Text2, new Rectangle(Theme.P(88), Theme.P(49), Width - Theme.P(94), Theme.P(18)), TextFormatFlags.EndEllipsis);
            }
            using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, Width - 1, 0, Width - 1, Height);
        }
    }
}
