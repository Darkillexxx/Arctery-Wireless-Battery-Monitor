using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Arctery
{
    // ================================================================== base controls

    class DarkControl : Control
    {
        protected bool hover, down;
        public Color Surface = Theme.Bg;

        public DarkControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            // quick repeated clicks are separate presses, not a "double click" that swallows the second press
            SetStyle(ControlStyles.StandardDoubleClick, false);
            // only controls that act take focus (see Focusable); the list does not scroll to them on a click
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            base.Font = Theme.UiFont(10f, false);
        }

        // ---- keyboard and screen readers
        // Toggles, sliders, buttons and menu items: reachable with Tab, a focus ring while using the keyboard,
        // Space / Enter act like a click, and a role (plus the row's title as name) for Narrator.
        protected void Focusable(AccessibleRole role)
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = role;
        }

        protected virtual void Activate() { OnClick(EventArgs.Empty); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (TabStop && Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { Activate(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F && Focused && ShowFocusCues && Width > 4 && Height > 4)   // WM_PAINT
                using (var g = CreateGraphics())
                using (var p = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), Math.Min(Theme.P(8), Height / 2f - 1)))
                using (var pen = new Pen(Theme.Accent, Theme.P(2)))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawPath(pen, p);
                }
        }

        // controls that track hover per item (the icon gallery) repaint only what changed
        protected bool RepaintOnHover = true;

        protected override void OnMouseEnter(EventArgs e) { hover = true; if (RepaintOnHover) Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; if (RepaintOnHover) Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; if (RepaintOnHover) Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; if (RepaintOnHover) Invalidate(); base.OnMouseUp(e); }

        // Paint diagnostics: enabled by the debug.paint file in the settings folder.
        public static bool PaintDebug;
        public static readonly Dictionary<string, int> PaintCounts = new Dictionary<string, int>();

        protected Graphics Prep(PaintEventArgs e)
        {
            if (PaintDebug)
            {
                string k = GetType().Name + (Text != null && Text.Length > 0 ? "[" + (Text.Length > 18 ? Text.Substring(0, 18) : Text) + "]" : "");
                int n;
                PaintCounts.TryGetValue(k, out n);
                PaintCounts[k] = n + 1;
            }
            var g = e.Graphics;
            g.Clear(Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            return g;
        }

        // a disabled control is dimmed
        protected void Dim(Graphics g)
        {
            if (Enabled) return;
            using (var b = new SolidBrush(Color.FromArgb(150, Surface))) g.FillRectangle(b, ClientRectangle);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected static void FillRound(Graphics g, RectangleF r, float rad, Color fill, Color border)
        {
            using (var p = Theme.Round(r, rad))
            {
                if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                if (border.A > 0) using (var pen = new Pen(border, 1f)) g.DrawPath(pen, p);
            }
        }
    }
}
