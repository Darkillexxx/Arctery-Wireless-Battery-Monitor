using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Arctery
{
    // Value slider in Windows 11 style: the thumb's dot grows under the mouse and shrinks while pressed.
    // The thumb never jumps: a click on the track glides it there, while dragging it trails the mouse smoothly
    // (between steps too), and on release it settles on the chosen value.
    class Slider : DarkControl, Anim.IAnimated
    {
        int min, max, val;
        bool drag;
        float shownX = -1, dot;      // animated thumb position and dot size (0 normal, 1 hover, -1 pressed)
        float dragX = -1;            // where the mouse holds the thumb while dragging
        public event EventHandler Changed;

        public Slider(int min, int max, int val)
        {
            this.min = min;
            this.max = max;
            this.val = Math.Max(min, Math.Min(max, val));
            Size = new Size(Theme.P(220), Theme.P(24));
            Cursor = Cursors.Hand;
            Focusable(AccessibleRole.Slider);
            Changed += (s, e) => { if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1); };
        }

        // Narrator reads the value, for example "90%"
        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }

        class Acc : ControlAccessibleObject
        {
            readonly Slider s;
            public Acc(Slider s) : base(s) { this.s = s; }
            public override string Value { get { return s.val + "%"; } }
        }

        // ← / → (and ↓ / ↑) move one step, Home / End to the ends
        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
        }
        protected override void Activate() { }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int step = Math.Max(1, Step), v = val;
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) v -= step;
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) v += step;
            else if (e.KeyCode == Keys.Home) v = min;
            else if (e.KeyCode == Keys.End) v = max;
            v = Math.Max(min, Math.Min(max, v));
            if (Enabled && v != val)
            {
                val = v;
                Anim.Start(this);
                Invalidate();
                if (Changed != null) Changed(this, EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        public int Value { get { return val; } }
        public int Step = 1;     // values snap to min + k·Step
        bool stepLabels;
        // Show the value under every step (for a few coarse steps, like 80 / 85 / 90 / 95 / 100 %).
        public bool StepLabels
        {
            get { return stepLabels; }
            set { stepLabels = value; Height = Theme.P(value ? 42 : 24); Invalidate(); }
        }

        public int Min { get { return min; } }
        public int Max { get { return max; } }
        public float XFor(int v) { return X(v); }

        // With labels the track is inset a bit more, so "80%" / "100%" under its ends fit.
        int Edge { get { return stepLabels ? Theme.P(16) : Theme.P(9); } }
        float X(int v) { return Edge + (Width - 2 * Edge) * (v - min) / (float)(max - min); }

        void SetFrom(int px)
        {
            float t = (px - Edge) / (float)(Width - 2 * Edge);
            int v = (int)Math.Round(min + t * (max - min));
            if (Step > 1) v = min + (int)Math.Round((v - min) / (double)Step) * Step;
            v = Math.Max(min, Math.Min(max, v));
            if (v != val)
            {
                val = v;
                Anim.Start(this);
                Invalidate();
                if (Changed != null) Changed(this, EventArgs.Empty);
            }
        }

        float Clamp(int px) { return Math.Max(X(min), Math.Min(X(max), px)); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            drag = true;
            dragX = Clamp(e.X);
            SetFrom(e.X);
            base.OnMouseDown(e);
            Anim.Start(this);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (drag) { dragX = Clamp(e.X); SetFrom(e.X); Anim.Start(this); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; dragX = -1; base.OnMouseUp(e); Anim.Start(this); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Anim.Start(this); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Anim.Start(this); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); shownX = -1; }

        float DotTarget { get { return !Enabled ? 0 : (down || drag) ? -1 : hover ? 1 : 0; } }

        bool Anim.IAnimated.Step(float dt)
        {
            if (IsDisposed) return false;
            bool held = drag && dragX >= 0;
            float tx = held ? dragX : X(val);
            // close behind the mouse while dragging, a softer glide when settling or after a click
            shownX = shownX < 0 ? tx : Anim.Approach(shownX, tx, dt, held ? 0.018f : 0.055f);
            dot = Anim.Approach(dot, DotTarget, dt, 0.035f);
            Invalidate();
            return shownX != tx || dot != DotTarget;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            float cy = stepLabels ? Theme.P(12) : Height / 2f;
            float th = Theme.P(4);
            FillRound(g, new RectangleF(Edge, cy - th / 2, Width - 2 * Edge, th), th / 2, Theme.BorderHi, Color.Empty);
            float x = shownX < 0 ? X(val) : shownX;
            var acc = Enabled ? Theme.Accent : Theme.Text3;   // no accent while disabled
            // with coarse steps — small marks where the thumb can stop
            if (Step > 1)
                using (var b = new SolidBrush(Theme.Text3))
                    for (int v = min; v <= max; v += Step)
                    {
                        float vx = X(v), r = Theme.P(2);
                        if (vx > x + Theme.P(10)) g.FillEllipse(b, vx - r / 2, cy - r / 2, r, r);
                    }
            FillRound(g, new RectangleF(Edge, cy - th / 2, x - Edge, th), th / 2, acc, Color.Empty);
            // the value under every step: 80% 85% 90% …; the chosen one stands out
            if (stepLabels && Step > 1)
                for (int v = min; v <= max; v += Step)
                {
                    bool on = v == val;
                    var r = new Rectangle((int)X(v) - Theme.P(22), Theme.P(24), Theme.P(44), Theme.P(16));
                    Theme.DrawText(g, v + "%", Theme.UiFont(8f, on), on ? Theme.Text : Theme.Text3, r,
                                   TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPadding);
                }
            float d = Theme.P(18);
            using (var b = new SolidBrush(Theme.Card)) g.FillEllipse(b, x - d / 2, cy - d / 2, d, d);
            using (var p = new Pen(Theme.BorderHi)) g.DrawEllipse(p, x - d / 2, cy - d / 2, d, d);
            float d2 = Theme.P(9) + (dot > 0 ? Theme.P(3) * dot : Theme.P(2) * dot);   // 7 pressed · 9 · 12 hover
            using (var b = new SolidBrush(acc)) g.FillEllipse(b, x - d2 / 2, cy - d2 / 2, d2, d2);
            Dim(g);
        }
    }
}
