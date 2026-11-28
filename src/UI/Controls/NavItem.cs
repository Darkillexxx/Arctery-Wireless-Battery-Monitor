using System;
using System.Drawing;
using System.Windows.Forms;

namespace Arctery
{
    // Sidebar menu item.
    class NavItem : DarkControl
    {
        public string IconId;
        public bool Selected;
        public bool Badge;   // a dot at the end: something new on this page (an update)

        public NavItem(string icon, string text)
        {
            IconId = icon;
            Text = text;
            Height = Theme.P(40);
            Cursor = Cursors.Hand;
            Surface = Theme.Side;
            BackColor = Theme.Side;
            Focusable(AccessibleRole.PageTab);
            AccessibleName = text;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new RectangleF(Theme.P(10), 1, Width - Theme.P(20), Height - 2);
            if (Selected) FillRound(g, r, Theme.P(8), Theme.CardSel, Color.Empty);
            else if (hover) FillRound(g, r, Theme.P(8), Theme.Card, Color.Empty);
            if (Selected) FillRound(g, new RectangleF(Theme.P(10), Height / 2f - Theme.P(8), Theme.P(3), Theme.P(16)), Theme.P(2), Theme.Accent, Color.Empty);
            Color c = Selected ? Theme.Text : (hover ? Theme.Text : Theme.Text2);
            IconLib.Draw(g, IconId, new RectangleF(Theme.P(24), (Height - Theme.P(18)) / 2f, Theme.P(18), Theme.P(18)), Selected ? Theme.Accent : c);
            Theme.DrawText(g, Text, Theme.UiFont(10f, Selected), c, new Rectangle(Theme.P(54), 0, Width - Theme.P(60), Height), TextFormatFlags.VerticalCenter);
            if (Badge)
            {
                float d = Theme.P(8);
                FillRound(g, new RectangleF(Width - Theme.P(30), (Height - d) / 2f, d, d), d / 2f, Theme.Accent, Color.Empty);
            }
        }
    }
}
