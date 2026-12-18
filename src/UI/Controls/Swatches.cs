using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Arctery
{
    // Color swatches (circles).
    class Swatches : DarkControl
    {
        readonly string[] vals;
        readonly bool autoIsAccent;
        string sel = "";
        int hov = -1;
        public event EventHandler Changed;

        public static readonly string[] IconColors =
            { "", "accent", "level", "#FFFFFF", "#FF5A5F", "#FF9F43", "#FFD43B", "#51CF66", "#22D3EE", "#4C8DFF", "#A78BFA", "#F472B6" };
        public static readonly string[] AccentColors =
            { "", "#4C8DFF", "#7C5CFF", "#A78BFA", "#F472B6", "#FF5A5F", "#FF9F43", "#FFD43B", "#51CF66", "#22D3EE" };

        public Swatches(string[] vals, bool autoIsAccent)
        {
            this.vals = vals;
            this.autoIsAccent = autoIsAccent;
            Cursor = Cursors.Hand;
            Height = Theme.P(34);
            Width = (vals.Length + 1) * (Theme.P(26) + Theme.P(10));
            Focusable(AccessibleRole.List);
        }

        // Keyboard: ← / → pick the neighbouring color, Enter or Space opens the custom color picker (the + circle).
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void Activate() { PickCustom(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right))
            {
                int i = Array.IndexOf(vals, sel);
                if (i < 0) i = vals.Length;   // a custom color sits on the + circle, after the presets
                int to = i + (e.KeyCode == Keys.Right ? 1 : -1);
                if (to >= 0 && to < vals.Length) Pick(vals[to]);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        void Pick(string v)
        {
            sel = v;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        void PickCustom()
        {
            Color cur;
            if (!TrayApp.TryParseHex(sel, out cur)) cur = Theme.Accent;
            string picked = ColorPicker.Pick(FindForm(), cur);
            if (picked != null) Pick(picked);
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }

        class Acc : ControlAccessibleObject
        {
            readonly Swatches s;
            public Acc(Swatches s) : base(s) { this.s = s; }
            public override string Value { get { return Describe(s.sel, s.autoIsAccent); } }
        }

        public string Selected
        {
            get { return sel; }
            set { sel = value ?? ""; Invalidate(); }
        }

        public static string Describe(string v, bool autoIsAccent)
        {
            if (string.IsNullOrEmpty(v)) return autoIsAccent ? L.T("color.windows") : L.T("color.auto");
            if (v == "accent") return L.T("color.accent");
            if (v == "level") return L.T("color.level");
            return L.T("color.custom");   // a picked color: the swatch shows it, no hex code needed
        }

        public int Count { get { return vals.Length; } }
        public string ValueAt(int i) { return vals[i]; }
        public Rectangle SlotBounds(int i) { return Slot(i); }

        // On a narrow window the swatches wrap onto a second row instead of being cut off.
        int Cols
        {
            get
            {
                int step = Theme.P(26) + Theme.P(10);
                return Math.Max(1, (Width - Theme.P(4) + Theme.P(10)) / step);
            }
        }

        Rectangle Slot(int i)
        {
            int d = Theme.P(26), gap = Theme.P(10), row = Theme.P(34);
            int cols = Cols;
            return new Rectangle(Theme.P(4) + (i % cols) * (d + gap), (i / cols) * row + (row - d) / 2, d, d);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            int rows = (vals.Length + 1 + Cols - 1) / Cols;
            int h = rows * Theme.P(34);
            if (Height != h) Height = h;
        }

        int Hit(Point p)
        {
            for (int i = 0; i <= vals.Length; i++) if (Slot(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hov) { hov = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        // the hover ring must not stay on a swatch after the mouse has left the row
        protected override void OnMouseLeave(EventArgs e)
        {
            hov = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h < 0) return;
            if (h < vals.Length) Pick(vals[h]);
            else PickCustom();
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            bool selFound = false;
            for (int i = 0; i <= vals.Length; i++)
            {
                var r = Slot(i);
                string v = i < vals.Length ? vals[i] : null;
                bool isSel = v != null ? v == sel : false;
                if (v == null && !selFound && !string.IsNullOrEmpty(sel) && Array.IndexOf(vals, sel) < 0) isSel = true;
                if (isSel) selFound = true;
                var rf = new RectangleF(r.X, r.Y, r.Width, r.Height);
                if (v == null)
                {
                    // "custom color"
                    Color custom;
                    if (isSel && TrayApp.TryParseHex(sel, out custom))
                        using (var b = new SolidBrush(custom)) g.FillEllipse(b, rf);
                    else
                        using (var b = new SolidBrush(Theme.Field)) g.FillEllipse(b, rf);
                    using (var p = new Pen(Theme.Text3, 1.2f))
                    {
                        p.DashStyle = DashStyle.Dash;
                        g.DrawEllipse(p, rf);
                    }
                    if (!isSel)
                        Theme.DrawText(g, "+", Theme.UiFont(11f, true), Theme.Text2, r, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                else if (v == "")
                {
                    if (autoIsAccent)
                    {
                        // "as in Windows": always the Windows accent, not the color picked here
                        var wa = TrayApp.WindowsAccentColor();
                        using (var b = new SolidBrush(wa)) g.FillEllipse(b, rf);
                        // a small screen icon: "the color your system uses"
                        float k = rf.Width * 0.24f;
                        IconLib.Draw(g, "lucide:monitor", RectangleF.Inflate(rf, -k, -k),
                                     wa.GetBrightness() > 0.62f ? Color.FromArgb(25, 25, 25) : Color.White);
                    }
                    else
                    {
                        using (var b = new SolidBrush(Color.White)) g.FillPie(b, r, 90, 180);
                        using (var b = new SolidBrush(Color.FromArgb(30, 30, 30))) g.FillPie(b, r, 270, 180);
                        using (var p = new Pen(Theme.Text3)) g.DrawEllipse(p, rf);
                    }
                }
                else if (v == "accent")
                {
                    // the app's accent color — with the palette sign of the "Accent color" setting it follows
                    var ac = TrayApp.AccentColor();
                    using (var b = new SolidBrush(ac)) g.FillEllipse(b, rf);
                    float k = rf.Width * 0.24f;
                    IconLib.Draw(g, "lucide:palette", RectangleF.Inflate(rf, -k, -k),
                                 ac.GetBrightness() > 0.62f ? Color.FromArgb(25, 25, 25) : Color.White);
                }
                else if (v == "level")
                {
                    using (var lg = new LinearGradientBrush(rf, Color.Red, Color.Lime, LinearGradientMode.Horizontal))
                    {
                        var cb = new ColorBlend(3);
                        cb.Colors = new[] { Color.FromArgb(0xFF, 0x55, 0x4A), Color.FromArgb(0xFF, 0xD6, 0x3A), Color.FromArgb(0x4C, 0xDB, 0x6A) };
                        cb.Positions = new[] { 0f, 0.5f, 1f };
                        lg.InterpolationColors = cb;
                        g.FillEllipse(lg, rf);
                    }
                }
                else
                {
                    Color c;
                    TrayApp.TryParseHex(v, out c);
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, rf);
                }
                if (isSel || i == hov)
                {
                    float o = Theme.P(3);
                    using (var p = new Pen(isSel ? Theme.Text : Theme.Text3, isSel ? 2f : 1f))
                        g.DrawEllipse(p, rf.X - o, rf.Y - o, rf.Width + 2 * o, rf.Height + 2 * o);
                }
            }
        }
    }
}
