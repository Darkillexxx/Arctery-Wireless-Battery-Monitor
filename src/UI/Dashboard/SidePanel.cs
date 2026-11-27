using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Arctery
{
    // Sidebar with the logo.
    class SidePanel : Panel
    {
        public string Footer = "";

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
            Theme.DrawText(g, L.T("app.sub"), Theme.UiFont(9f, false), Theme.Text2, new Rectangle(Theme.P(74), Theme.P(49), Width - Theme.P(80), Theme.P(18)), TextFormatFlags.EndEllipsis);
            using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, Width - 1, 0, Width - 1, Height);
            Theme.DrawText(g, Footer, Theme.UiFont(8.5f, false), Theme.Text3, new Rectangle(Theme.P(22), Height - Theme.P(40), Width - Theme.P(36), Theme.P(22)), TextFormatFlags.EndEllipsis);
        }
    }
}
