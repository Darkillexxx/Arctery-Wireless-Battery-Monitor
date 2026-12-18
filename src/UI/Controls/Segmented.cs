using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Arctery
{
    // Segmented choice (like a tab switcher).
    class Segmented : DarkControl
    {
        readonly string[] items;
        int sel, hov = -1;
        public event EventHandler Changed;
        public event EventHandler Reclicked;      // click on the already selected option
        public Func<int, Color?> Dot;             // colored dot before the label (e.g. "custom color")

        public Segmented(params string[] items)
        {
            this.items = items;
            Height = Theme.P(32);
            Cursor = Cursors.Hand;
            Width = PreferredW();
            Focusable(AccessibleRole.PageTabList);
        }

        // Narrator reads the chosen option and hears when it changes
        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }

        class Acc : ControlAccessibleObject
        {
            readonly Segmented s;
            public Acc(Segmented s) : base(s) { this.s = s; }
            public override string Value { get { return s.sel >= 0 && s.sel < s.items.Length ? s.items[s.sel] : null; } }
        }

        void Announce() { if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1); }

        // ← / → pick the neighbouring option
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void Activate() { }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int to = e.KeyCode == Keys.Left ? sel - 1 : e.KeyCode == Keys.Right ? sel + 1 : -1;
            if (Enabled && to >= 0 && to < items.Length && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right))
            {
                sel = to;
                Invalidate();
                Announce();
                if (Changed != null) Changed(this, EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        public int Selected
        {
            get { return sel; }
            set { if (sel != value) { sel = value; Invalidate(); Announce(); } }
        }

        Color? DotAt(int i) { return Dot != null ? Dot(i) : null; }

        int ItemW(int i) { return Theme.Measure(items[i], Font).Width + Theme.P(26) + (Dot != null && DotAt(i) != null ? Theme.P(14) : 0); }

        public int PreferredW()
        {
            int w = Theme.P(6);
            for (int i = 0; i < items.Length; i++) w += ItemW(i);
            return w;
        }

        public int Count { get { return items.Length; } }
        public Rectangle ItemBounds(int i) { return ItemRect(i); }

        Rectangle ItemRect(int i)
        {
            int total = PreferredW() - Theme.P(6);
            float k = (Width - Theme.P(6)) / (float)Math.Max(1, total);
            int x = Theme.P(3);
            for (int j = 0; j < i; j++) x += (int)(ItemW(j) * k);
            return new Rectangle(x, Theme.P(3), (int)(ItemW(i) * k), Height - Theme.P(6));
        }

        int Hit(Point p)
        {
            for (int i = 0; i < items.Length; i++) if (ItemRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hov) { hov = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h >= 0 && h != sel)
            {
                sel = h;
                Invalidate();
                Announce();
                if (Changed != null) Changed(this, EventArgs.Empty);
            }
            else if (h >= 0 && Reclicked != null) Reclicked(this, EventArgs.Empty);
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.P(8), Theme.Field, Theme.Border);
            var acc = Theme.Accent;
            for (int i = 0; i < items.Length; i++)
            {
                var r = ItemRect(i);
                if (i == sel) FillRound(g, r, Theme.P(6), acc, Color.Empty);
                else if (i == hov) FillRound(g, r, Theme.P(6), Theme.CardHover, Color.Empty);
                var dot = DotAt(i);
                var tr = r;
                if (dot != null)
                {
                    int d = Theme.P(10);
                    int tw = Theme.Measure(items[i], Font).Width;
                    int x0 = r.X + (r.Width - (d + Theme.P(6) + tw)) / 2;
                    var dr = new RectangleF(x0, r.Y + (r.Height - d) / 2f, d, d);
                    using (var b = new SolidBrush(dot.Value)) g.FillEllipse(b, dr);
                    using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 1f)) g.DrawEllipse(pen, dr);
                    tr = new Rectangle(x0 + d + Theme.P(6), r.Y, r.Right - (x0 + d + Theme.P(6)), r.Height);
                }
                Theme.DrawText(g, items[i], Font, i == sel ? Color.White : (i == hov ? Theme.Text : Theme.Text2), tr,
                               (dot != null ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            Dim(g);
        }
    }
}
