using System;
using System.Drawing;
using System.Windows.Forms;

namespace Arctery
{
    // On/off toggle in Windows 11 style, animated: the knob slides across and the track fills with the accent,
    // the knob grows a little under the mouse and stretches while pressed.
    class Toggle : DarkControl, Anim.IAnimated
    {
        bool on;
        float pos, hov, press;      // 0..1, animated towards on / hover / down
        public event EventHandler Changed;

        public Toggle()
        {
            Size = new Size(Theme.P(44), Theme.P(22));
            Cursor = Cursors.Hand;
            Focusable(AccessibleRole.CheckButton);
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }

        class Acc : ControlAccessibleObject
        {
            readonly Toggle t;
            public Acc(Toggle t) : base(t) { this.t = t; }
            public override AccessibleStates State { get { return base.State | (t.Checked ? AccessibleStates.Checked : AccessibleStates.None); } }
        }

        public bool Checked
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                if (Visible && IsHandleCreated) Anim.Start(this);
                else pos = on ? 1 : 0;      // set while loading a page: no animation
                Invalidate();
                Announce();
            }
        }

        public void Flip()
        {
            on = !on;
            Anim.Start(this);
            Invalidate();
            Announce();
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        // Narrator hears the switch go on or off
        void Announce() { if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); }

        protected override void OnClick(EventArgs e)
        {
            Flip();
            base.OnClick(e);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Anim.Start(this); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Anim.Start(this); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Anim.Start(this); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Anim.Start(this); }

        bool Anim.IAnimated.Step(float dt)
        {
            if (IsDisposed) return false;
            pos = Anim.Approach(pos, on ? 1 : 0, dt, 0.045f);
            hov = Anim.Approach(hov, hover && Enabled ? 1 : 0, dt, 0.04f);
            press = Anim.Approach(press, down && Enabled ? 1 : 0, dt, 0.03f);
            Invalidate();
            return pos != (on ? 1 : 0) || hov != (hover && Enabled ? 1 : 0) || press != (down && Enabled ? 1 : 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            var acc = Enabled ? Theme.Accent : Theme.Text3;   // no accent while disabled

            // track: from the empty outline to the accent fill
            Color offFill = Theme.Mix(Theme.Field, Theme.CardHover, hov);
            Color onFill = Theme.Mix(acc, Color.White, 0.12f * hov);
            Color fill = Theme.Mix(offFill, onFill, pos);
            Color border = Color.FromArgb((int)(255 * (1 - pos)), Theme.Text3);
            FillRound(g, r, r.Height / 2, fill, border.A > 4 ? border : Color.Empty);

            // knob: grows on hover, stretches towards the middle while pressed
            float d = r.Height - Theme.P(10) + Theme.P(2) * hov;
            float stretch = Theme.P(5) * press;
            float left = r.X + Theme.P(5), right = r.Right - d - Theme.P(5);
            float x = left + (right - left) * pos;
            float w = d + stretch;
            x -= stretch * pos;             // on the right the knob stretches to the left
            Color knob = Theme.Mix(Theme.Text2, Color.White, pos);
            using (var b = new SolidBrush(knob))
            using (var path = Theme.Round(new RectangleF(x, r.Y + (r.Height - d) / 2, w, d), d / 2))
                g.FillPath(b, path);
            Dim(g);
        }
    }
}
