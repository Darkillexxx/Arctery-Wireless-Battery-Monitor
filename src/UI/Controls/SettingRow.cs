using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Arctery
{
    // Settings row: icon, title, description — and a control on the right.
    class SettingRow : DarkControl
    {
        public string Title, Desc, IconId;
        public readonly Control RightControl;

        public SettingRow(string icon, string title, string desc, Control right)
        {
            IconId = icon;
            Title = title;
            Desc = desc;
            RightControl = right;
            Height = Theme.P(desc != null ? 70 : 58);
            if (right != null) { right.AccessibleName = title; right.AccessibleDescription = desc; }
            if (right is Toggle) Cursor = Cursors.Hand;
            if (right != null)
            {
                var dc = right as DarkControl;
                if (dc != null) dc.Surface = Theme.Card;
                right.BackColor = Theme.Card;
                Controls.Add(right);
            }
        }

        public void SetDesc(string d)
        {
            Desc = d;
            if (RightControl != null) RightControl.AccessibleDescription = d;
            FitHeight();
            Invalidate();
        }

        // like Windows 11 settings: clicking anywhere on the row flips the toggle
        protected override void OnClick(EventArgs e)
        {
            var t = RightControl as Toggle;
            if (t != null) t.Flip();
            base.OnClick(e);
        }

        int TextLeft { get { return Theme.P(18) + (IconId != null ? Theme.P(36) : 0); } }
        int TextRight { get { return RightControl != null ? Width - Theme.P(18) - RightControl.Width - Theme.P(16) : Width - Theme.P(18); } }

        int DescHeight()
        {
            int w = Math.Max(Theme.P(60), TextRight - TextLeft);
            return TextRenderer.MeasureText(Desc, Theme.UiFont(9f, false), new Size(w, int.MaxValue),
                                            TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height;
        }

        // a long description (in some languages) wraps to a second line and the row grows taller
        void FitHeight()
        {
            if (Width < Theme.P(120)) return;
            int h = Theme.P(58);
            if (Desc != null)
            {
                int dh = Math.Min(DescHeight(), Theme.P(54));
                h = Math.Max(Theme.P(70), Theme.P(22) + Theme.P(26) + dh);
            }
            if (Height != h) Height = h;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            FitHeight();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            if (RightControl != null) RightControl.Location = new Point(Width - Theme.P(18) - RightControl.Width, (Height - RightControl.Height) / 2);
            base.OnLayout(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.P(12), Theme.Card, Theme.Border);
            Color tc = Enabled ? Theme.Text : Theme.Text3, dc = Enabled ? Theme.Text2 : Theme.Text3;
            int x = TextLeft;
            if (IconId != null)
                IconLib.Draw(g, IconId, new RectangleF(Theme.P(18), (Height - Theme.P(20)) / 2f, Theme.P(20), Theme.P(20)), Enabled ? Theme.Text2 : Theme.Text3);
            int rightEdge = TextRight;
            if (Desc != null)
            {
                int dh = Math.Min(DescHeight(), Theme.P(54));
                int total = Theme.P(24) + dh;
                int top = (Height - total) / 2;
                Theme.DrawText(g, Title, Theme.UiFont(10.5f, false), tc, new Rectangle(x, top, rightEdge - x, Theme.P(22)), TextFormatFlags.EndEllipsis);
                Theme.DrawText(g, Desc, Theme.UiFont(9f, false), dc, new Rectangle(x, top + Theme.P(24), rightEdge - x, dh + 2),
                               TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis);
            }
            else
            {
                Theme.DrawText(g, Title, Theme.UiFont(10.5f, false), tc, new Rectangle(x, 0, rightEdge - x, Height), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
