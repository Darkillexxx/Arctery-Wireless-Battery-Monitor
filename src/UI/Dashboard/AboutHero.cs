using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Arctery
{
    class AboutHero : DarkControl
    {
        public AboutHero()
        {
            Height = Theme.P(120);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var acc = Theme.Accent;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Theme.Round(r, Theme.P(16)))
            using (var b = new LinearGradientBrush(r, Theme.Mix(Theme.Card, acc, 0.22f), Theme.Card, LinearGradientMode.Horizontal))
            {
                g.FillPath(b, p);
                using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            Logo.Draw(g, new RectangleF(Theme.P(20), (Height - Theme.P(72)) / 2f, Theme.P(72), Theme.P(72)));
            int x = Theme.P(108);
            Theme.DrawText(g, "Arctery " + Program.Version, Theme.DisplayFont(18f, true), Theme.Text, new Rectangle(x, Theme.P(30), Width - x - Theme.P(20), Theme.P(32)), TextFormatFlags.Default);
            Theme.DrawText(g, L.T("about.tag"), Theme.UiFont(9.5f, false), Theme.Text2,
                           new Rectangle(x, Theme.P(64), Width - x - Theme.P(20), Theme.P(22)), TextFormatFlags.EndEllipsis);
        }
    }
}
