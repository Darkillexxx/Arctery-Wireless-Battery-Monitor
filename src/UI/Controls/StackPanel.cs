using System;
using System.Drawing;
using System.Windows.Forms;

namespace Arctery
{
    // ================================================================== layout

    // Full-width vertical list with scrolling.
    class StackPanel : Panel
    {
        public int Spacing;

        public StackPanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            AutoScroll = true;
            BackColor = Theme.Bg;
            Spacing = Theme.P(10);
            Padding = new Padding(Theme.P(28), Theme.P(6), Theme.P(28), Theme.P(28));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkScroll(this);
        }

        // A click does not jump to the focused element (otherwise a bottom row "slides away" from under the mouse);
        // moving with Tab does scroll it into view.
        protected override Point ScrollToControl(Control activeControl)
        {
            return Control.MouseButtons != MouseButtons.None ? DisplayRectangle.Location : base.ScrollToControl(activeControl);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int y = Padding.Top + AutoScrollPosition.Y;
            int w = ClientSize.Width - Padding.Horizontal;
            foreach (Control c in Controls)
            {
                if (!c.Visible) continue;
                if (c.Left != Padding.Left || c.Top != y || c.Width != w) c.SetBounds(Padding.Left, y, w, c.Height);
                y += c.Height + Spacing;
            }
            var min = new Size(0, y - AutoScrollPosition.Y - Spacing + Padding.Bottom);
            if (AutoScrollMinSize != min) AutoScrollMinSize = min;
            // the base layout updates the scroll bar — without it the list did not scroll and the bottom rows were unreachable
            base.OnLayout(e);
        }
    }
}
