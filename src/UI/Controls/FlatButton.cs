using System;
using System.Drawing;
using System.Windows.Forms;

namespace Arctery
{
    class FlatButton : DarkControl
    {
        public bool Primary;
        public bool Danger;   // red, for an action that deletes something
        public string IconId;

        public FlatButton(string text, bool primary, string icon)
        {
            Text = text;
            Primary = primary;
            IconId = icon;
            Focusable(AccessibleRole.PushButton);
            Height = Theme.P(34);
            Width = PreferredW();
            Cursor = Cursors.Hand;
        }

        // The icon has ~1.5 px of its own whitespace on a 16 px box, so the left side is a touch smaller —
        // the visible gaps on both sides end up equal.
        int PadL { get { return Theme.P(IconId != null ? 12 : 14); } }
        int PadR { get { return Theme.P(14); } }
        int IconSlot { get { return IconId != null ? Theme.P(16) + Theme.P(7) : 0; } }

        public int PreferredW() { return PadL + IconSlot + Theme.Measure(Text, Font).Width + PadR; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            var acc = Danger ? TrayApp.CritTint : Theme.Accent;
            // a disabled button (e.g. "Show example" while notifications are off) loses its accent and fades like its row
            bool primary = (Primary || Danger) && Enabled;
            bool hot = hover && Enabled, pressed = down && Enabled;
            Color fill = primary ? (pressed ? Theme.Mix(acc, Color.Black, 0.15f) : hot ? Theme.Mix(acc, Color.White, 0.12f) : acc)
                                 : (pressed ? Theme.Card : hot ? Theme.CardHover : Theme.Card);
            FillRound(g, r, Theme.P(8), fill, primary ? Color.Empty : (hot ? Theme.BorderHi : Theme.Border));
            Color fc = primary ? Color.White : Theme.Text;
            var ts = Theme.Measure(Text, Font);
            int x = Math.Max(PadL, (Width - PreferredW()) / 2 + PadL); // if the button was stretched — center the content
            if (IconId != null) IconLib.Draw(g, IconId, new RectangleF(x, (Height - Theme.P(16)) / 2f, Theme.P(16), Theme.P(16)), fc);
            Theme.DrawText(g, Text, Font, fc, new Rectangle(x + IconSlot, 0, ts.Width + 2, Height), TextFormatFlags.VerticalCenter);
            Dim(g);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            base.OnEnabledChanged(e);
        }
    }
}
