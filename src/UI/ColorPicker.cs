// Custom dark color picker: saturation/brightness square, hue strip, HEX field, presets.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Arctery
{
    class ColorPicker : Form
    {
        float hue, sat, val;
        readonly SvBox sv;
        readonly HueBar hb;
        readonly DarkTextBox hex;
        readonly Preview preview;
        bool syncing;
        public string Result;

        static readonly string[] Presets =
        {
            "#FF5A5F", "#FF7A45", "#FF9F43", "#FFC53D", "#FFD43B", "#A3E635", "#51CF66", "#2DD4BF",
            "#22D3EE", "#38BDF8", "#4C8DFF", "#6366F1", "#7C5CFF", "#A78BFA", "#E879F9", "#F472B6",
            "#FB7185", "#FFFFFF", "#CBD5E1", "#94A3B8"
        };

        public static string Pick(IWin32Window owner, Color start)
        {
            using (var f = new ColorPicker(start))
            {
                f.ShowDialog(owner);
                return f.Result;
            }
        }

        public static Form ForShot(Color c) { return new ColorPicker(c); }

        ColorPicker(Color start)
        {
            Text = L.T("cp.title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.UiFont(10f, false);
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            try { Icon = TrayApp.AppIcon(32); } catch { }
            ClientSize = new Size(Theme.P(372), Theme.P(456));

            ToHsv(start, out hue, out sat, out val);

            int pad = Theme.P(20);
            sv = new SvBox(this);
            sv.Bounds = new Rectangle(pad, pad, Theme.P(296), Theme.P(200));
            hb = new HueBar(this);
            hb.Bounds = new Rectangle(sv.Right + Theme.P(14), pad, Theme.P(22), Theme.P(200));

            preview = new Preview(this);
            preview.Bounds = new Rectangle(pad, sv.Bottom + Theme.P(16), Theme.P(56), Theme.P(38));
            hex = new DarkTextBox("#RRGGBB");
            hex.Bounds = new Rectangle(preview.Right + Theme.P(12), sv.Bottom + Theme.P(16), Theme.P(140), Theme.P(38));
            hex.Box.MaxLength = 7;
            hex.Box.CharacterCasing = CharacterCasing.Upper;
            hex.Box.TextChanged += (s, e) =>
            {
                if (syncing) return;
                Color c;
                string t = hex.Box.Text.Trim();
                if (!t.StartsWith("#")) t = "#" + t;
                if (t.Length == 7 && TrayApp.TryParseHex(t, out c))
                {
                    ToHsv(c, out hue, out sat, out val);
                    Sync(false);
                }
            };

            var presets = new PresetRow(this);
            presets.Bounds = new Rectangle(pad - Theme.P(5), preview.Bottom + Theme.P(14), ClientSize.Width - 2 * pad + Theme.P(10), Theme.P(72));

            var ok = new FlatButton(L.T("btn.ok"), true, null);
            var cancel = new FlatButton(L.T("btn.cancel"), false, null);
            int by = ClientSize.Height - pad - ok.Height;
            ok.Width = Math.Max(ok.Width, Theme.P(110));
            cancel.Width = Math.Max(cancel.Width, Theme.P(110));
            ok.Location = new Point(ClientSize.Width - pad - ok.Width, by);
            cancel.Location = new Point(ok.Left - Theme.P(10) - cancel.Width, by);
            ok.Click += (s, e) => { Result = Hex(); Close(); };
            cancel.Click += (s, e) => { Result = null; Close(); };

            Controls.AddRange(new Control[] { sv, hb, preview, hex, presets, ok, cancel });
            Sync(true);
        }

        // snapshots: shown off screen without taking the focus
        protected override bool ShowWithoutActivation { get { return TrayApp.Shooting; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(Handle, Theme.Bg, true);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Result = null; Close(); }
            else if (e.KeyCode == Keys.Enter) { Result = Hex(); Close(); }
            base.OnKeyDown(e);
        }

        public Color Current { get { return FromHsv(hue, sat, val); } }

        string Hex()
        {
            var c = Current;
            return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        void Sync(bool updateText)
        {
            sv.Invalidate();
            hb.Invalidate();
            preview.Invalidate();
            if (updateText)
            {
                syncing = true;
                hex.Box.Text = Hex();
                hex.Box.SelectionStart = hex.Box.Text.Length;
                syncing = false;
            }
        }

        public void SetSv(float s, float v) { sat = Clamp(s); val = Clamp(v); Sync(true); }
        public void SetHue(float h) { hue = Math.Max(0, Math.Min(359.99f, h)); Sync(true); }
        public void SetColor(Color c) { ToHsv(c, out hue, out sat, out val); Sync(true); }
        public float Hue { get { return hue; } }
        public float Sat { get { return sat; } }
        public float Val { get { return val; } }

        static float Clamp(float v) { return Math.Max(0, Math.Min(1, v)); }

        public static Color FromHsv(float h, float s, float v)
        {
            float c = v * s;
            float x = c * (1 - Math.Abs((h / 60f) % 2 - 1));
            float m = v - c;
            float r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return Color.FromArgb(255, (int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }

        public static void ToHsv(Color c, out float h, out float s, out float v)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            float d = max - min;
            v = max;
            s = max <= 0 ? 0 : d / max;
            if (d <= 0) h = 0;
            else if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
        }

        // ---------------------------------------------------------- saturation/brightness square
        class SvBox : DarkControl
        {
            readonly ColorPicker cp;
            bool drag;
            public SvBox(ColorPicker cp) { this.cp = cp; Cursor = Cursors.Cross; }

            void Set(Point p)
            {
                cp.SetSv(p.X / (float)Math.Max(1, Width - 1), 1 - p.Y / (float)Math.Max(1, Height - 1));
            }

            protected override void OnMouseDown(MouseEventArgs e) { drag = true; Capture = true; Set(e.Location); base.OnMouseDown(e); }
            protected override void OnMouseMove(MouseEventArgs e) { if (drag) Set(e.Location); base.OnMouseMove(e); }
            protected override void OnMouseUp(MouseEventArgs e) { drag = false; Capture = false; base.OnMouseUp(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var r = new RectangleF(0, 0, Width, Height);
                using (var clip = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Theme.P(10)))
                {
                    g.SetClip(clip);
                    using (var b1 = new LinearGradientBrush(r, Color.White, FromHsv(cp.Hue, 1, 1), LinearGradientMode.Horizontal)) g.FillRectangle(b1, r);
                    using (var b2 = new LinearGradientBrush(r, Color.FromArgb(0, 0, 0, 0), Color.Black, LinearGradientMode.Vertical)) g.FillRectangle(b2, r);
                    g.ResetClip();
                    using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, clip);
                }
                float x = cp.Sat * (Width - 1), y = (1 - cp.Val) * (Height - 1);
                float d = Theme.P(14);
                using (var pen = new Pen(Color.White, Theme.P(2))) g.DrawEllipse(pen, x - d / 2, y - d / 2, d, d);
                using (var pen = new Pen(Color.FromArgb(120, 0, 0, 0), 1f)) g.DrawEllipse(pen, x - d / 2 - 1.5f, y - d / 2 - 1.5f, d + 3, d + 3);
            }
        }

        // ---------------------------------------------------------- hue strip
        class HueBar : DarkControl
        {
            readonly ColorPicker cp;
            bool drag;
            public HueBar(ColorPicker cp) { this.cp = cp; Cursor = Cursors.Hand; }

            void Set(int y) { cp.SetHue(360f * Math.Max(0, Math.Min(Height - 1, y)) / Math.Max(1, Height - 1)); }

            protected override void OnMouseDown(MouseEventArgs e) { drag = true; Capture = true; Set(e.Y); base.OnMouseDown(e); }
            protected override void OnMouseMove(MouseEventArgs e) { if (drag) Set(e.Y); base.OnMouseMove(e); }
            protected override void OnMouseUp(MouseEventArgs e) { drag = false; Capture = false; base.OnMouseUp(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var r = new RectangleF(Theme.P(4), 0, Width - Theme.P(8), Height);
                using (var path = Theme.Round(r, r.Width / 2))
                using (var lg = new LinearGradientBrush(new RectangleF(0, 0, Width, Height + 1), Color.Red, Color.Red, LinearGradientMode.Vertical))
                {
                    var cb = new ColorBlend(7);
                    cb.Colors = new Color[7];
                    cb.Positions = new float[7];
                    for (int i = 0; i < 7; i++) { cb.Colors[i] = FromHsv(Math.Min(359.9f, i * 60f), 1, 1); cb.Positions[i] = i / 6f; }
                    lg.InterpolationColors = cb;
                    g.FillPath(lg, path);
                }
                float y = cp.Hue / 360f * (Height - 1);
                var knob = new RectangleF(0.5f, y - Theme.P(5), Width - 1.5f, Theme.P(10));
                using (var path = Theme.Round(knob, Theme.P(4)))
                {
                    using (var b = new SolidBrush(FromHsv(cp.Hue, 1, 1))) g.FillPath(b, path);
                    using (var pen = new Pen(Color.White, Theme.P(2))) g.DrawPath(pen, path);
                }
            }
        }

        class Preview : DarkControl
        {
            readonly ColorPicker cp;
            public Preview(ColorPicker cp) { this.cp = cp; }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.P(8), cp.Current, Theme.BorderHi);
            }
        }

        class PresetRow : DarkControl
        {
            readonly ColorPicker cp;
            int hov = -1;
            public PresetRow(ColorPicker cp) { this.cp = cp; Cursor = Cursors.Hand; }

            int PerRow { get { return 10; } }

            Rectangle Slot(int i)
            {
                int d = Theme.P(24), m = Theme.P(5);
                int gap = (Width - 2 * m - PerRow * d) / Math.Max(1, PerRow - 1);
                return new Rectangle(m + (i % PerRow) * (d + gap), (i / PerRow) * (d + Theme.P(12)) + Theme.P(5), d, d);
            }

            int Hit(Point p)
            {
                for (int i = 0; i < Presets.Length; i++) if (Rectangle.Inflate(Slot(i), 3, 3).Contains(p)) return i;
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
                Color c;
                if (h >= 0 && TrayApp.TryParseHex(Presets[h], out c)) { cp.SetColor(c); Invalidate(); }
                base.OnMouseClick(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = Prep(e);
                var cur = cp.Current;
                for (int i = 0; i < Presets.Length; i++)
                {
                    Color c;
                    TrayApp.TryParseHex(Presets[i], out c);
                    var r = Slot(i);
                    var rf = new RectangleF(r.X, r.Y, r.Width, r.Height);
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, rf);
                    bool sel = c.R == cur.R && c.G == cur.G && c.B == cur.B;
                    if (sel || i == hov)
                    {
                        float o = Theme.P(3);
                        using (var p = new Pen(sel ? Theme.Text : Theme.Text3, sel ? 2f : 1f))
                            g.DrawEllipse(p, rf.X - o, rf.Y - o, rf.Width + 2 * o, rf.Height + 2 * o);
                    }
                }
            }
        }
    }
}
