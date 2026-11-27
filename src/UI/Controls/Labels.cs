using System;
using System.Drawing;
using System.Windows.Forms;

namespace Arctery
{
    class SectionLabel : DarkControl
    {
        // Hint: the current choice, shown after the caption in normal case ("ICON COLOR   Automatic").
        public string Hint;

        public SectionLabel(string text)
        {
            Text = text;
            Height = Theme.P(34);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            string cap = L.Upper(Text);
            var f = Theme.UiFont(8.5f, true);
            var r = new Rectangle(Theme.P(2), 0, Width - Theme.P(2), Height - Theme.P(6));
            Theme.DrawText(g, cap, f, Theme.Text3, r, TextFormatFlags.Bottom);
            if (!string.IsNullOrEmpty(Hint))
            {
                int w = Theme.Measure(cap, f).Width + Theme.P(10);
                var hf = Theme.UiFont(8.5f, false);
                var hr = new Rectangle(r.X + w, r.Y, r.Width - w, r.Height);
                Theme.DrawText(g, L.Cap(Hint), hf, Theme.Text2, hr, TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis);
            }
        }
    }

    class PageHeader : DarkControl
    {
        public string Subtitle;

        public PageHeader(string title, string subtitle)
        {
            Text = title;
            Subtitle = subtitle;
            Height = Theme.P(88);
            Dock = DockStyle.Top;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            Theme.DrawText(g, Text, Theme.DisplayFont(20f, true), Theme.Text, new Rectangle(Theme.P(28), Theme.P(22), Width - Theme.P(56), Theme.P(36)), TextFormatFlags.Default);
            Theme.DrawText(g, Subtitle ?? "", Theme.UiFont(9.5f, false), Theme.Text2, new Rectangle(Theme.P(28), Theme.P(58), Width - Theme.P(56), Theme.P(20)), TextFormatFlags.EndEllipsis);
        }
    }
}
