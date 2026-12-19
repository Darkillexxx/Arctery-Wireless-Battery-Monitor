// Language selector: a button with the current language and a dark popup with all languages.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Arctery
{
    class LangButton : DarkControl
    {
        public string Value = "";      // "" — system language
        public event EventHandler Changed;
        LangPopup popup;
        DateTime popupClosedAt = DateTime.MinValue;

        public LangButton(string value)
        {
            Value = value ?? "";
            Height = Theme.P(36);
            Width = Theme.P(230);
            Cursor = Cursors.Hand;
            Focusable(AccessibleRole.ComboBox);   // Tab reaches it, Enter or Space opens the list
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }

        class Acc : ControlAccessibleObject
        {
            readonly LangButton b;
            public Acc(LangButton b) : base(b) { this.b = b; }
            public override string Value { get { return Label(b.Value); } }
        }

        public static string Label(string code)
        {
            if (string.IsNullOrEmpty(code)) return L.T("gen.lang.auto");
            int i = Array.IndexOf(L.Codes, code);
            return i >= 0 ? L.Names[i] : code;
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (popup != null && !popup.IsDisposed) { popup.Close(); return; }
            if ((DateTime.Now - popupClosedAt).TotalMilliseconds < 200) return; // the click that has just closed the list
            popup = new LangPopup(Value);
            popup.Picked += code =>
            {
                Value = code;
                Invalidate();
                if (Changed != null) Changed(this, EventArgs.Empty);
            };
            popup.FormClosed += (s, a) => { popup = null; popupClosedAt = DateTime.Now; Invalidate(); };
            var scr = PointToScreen(new Point(Width, Height + Theme.P(6)));
            var wa = Screen.FromPoint(scr).WorkingArea;
            int x = Math.Max(wa.Left + 8, Math.Min(scr.X - popup.Width, wa.Right - popup.Width - 8));
            int y = scr.Y;
            if (y + popup.Height > wa.Bottom - 8) y = Math.Max(wa.Top + 8, PointToScreen(Point.Empty).Y - popup.Height - Theme.P(6));
            popup.Location = new Point(x, y);
            popup.Show(FindForm());
        }


        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            bool open = popup != null && !popup.IsDisposed;
            FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.P(8),
                      hover || open ? Theme.CardHover : Theme.Field, open ? Theme.Accent : (hover ? Theme.BorderHi : Theme.Border));
            int x = Theme.P(12);
            IconLib.Draw(g, "lucide:globe", new RectangleF(x + Theme.P(2), (Height - Theme.P(18)) / 2f, Theme.P(18), Theme.P(18)), Theme.Text2);
            x += Theme.P(32);
            Theme.DrawText(g, Label(Value), Theme.PlainFont(10f, false), Theme.Text, new Rectangle(x, 0, Width - x - Theme.P(34), Height),
                           TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            IconLib.Draw(g, "lucide:chevron-down", new RectangleF(Width - Theme.P(28), (Height - Theme.P(16)) / 2f, Theme.P(16), Theme.P(16)), Theme.Text2);
        }
    }

    class LangPopup : Form
    {
        public event Action<string> Picked;
        readonly string current;
        readonly List<string> items = new List<string>();
        int hov = -1;
        readonly DateTime shownAt = DateTime.Now;

        const int Cols = 2;

        public LangPopup(string current)
        {
            this.current = current ?? "";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Card;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            items.Add("");
            items.AddRange(L.Codes);
            ClientSize = new Size(Pad * 2 + Cols * CellW + (Cols - 1) * Theme.P(4), Pad * 2 + CellH + Gap + Rows * CellH);
        }

        int Pad { get { return Theme.P(8); } }
        int CellW { get { return Theme.P(200); } }
        int CellH { get { return Theme.P(36); } }

        int Gap { get { return Theme.P(9); } }
        int Rows { get { return (items.Count - 1 + Cols - 1) / Cols; } }

        // "System language" across the whole width on top; below it the languages in two equal columns,
        // read top to bottom
        Rectangle Cell(int i)
        {
            if (i == 0) return new Rectangle(Pad, Pad, Cols * CellW + (Cols - 1) * Theme.P(4), CellH);
            int j = i - 1, c = j / Rows, r = j % Rows;
            return new Rectangle(Pad + c * (CellW + Theme.P(4)), Pad + CellH + Gap + r * CellH, CellW, CellH);
        }

        int Hit(Point p)
        {
            for (int i = 0; i < items.Count; i++) if (Cell(i).Contains(p)) return i;
            return -1;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                cp.ExStyle |= 0x80;       // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        // snapshots: shown off screen without taking the focus
        protected override bool ShowWithoutActivation { get { return TrayApp.Shooting; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(Handle, Theme.Card, true);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hov) { hov = h; Invalidate(); }
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hov = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int h = Hit(e.Location);
            if (h < 0) return;
            Pick(h);
        }

        void Pick(int h)
        {
            string code = items[h];
            Close();
            if (code != current && Picked != null) Picked(code);
        }

        // Arrows move through the two columns ("System language" above them), Enter or Space picks
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter || keyData == Keys.Space)
            {
                if (hov >= 0) Pick(hov); else Close();
                return true;
            }
            if (keyData != Keys.Up && keyData != Keys.Down && keyData != Keys.Left && keyData != Keys.Right)
                return base.ProcessCmdKey(ref msg, keyData);
            int i = hov >= 0 ? hov : Math.Max(0, items.IndexOf(current)), to = i;
            int r = i > 0 ? (i - 1) % Rows : -1;
            if (keyData == Keys.Up) to = r > 0 ? i - 1 : 0;
            else if (keyData == Keys.Down) to = i == 0 ? 1 : (r < Rows - 1 && i + 1 < items.Count ? i + 1 : i);
            else if (keyData == Keys.Left) to = i > Rows ? i - Rows : i;
            else if (i > 0 && i + Rows < items.Count) to = i + Rows;
            if (hov < 0 || to != hov) { hov = to; Invalidate(); }
            return true;
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if ((DateTime.Now - shownAt).TotalMilliseconds > 150) Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Card);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var acc = Theme.Accent;
            for (int i = 0; i < items.Count; i++)
            {
                var r = Cell(i);
                string code = items[i];
                bool sel = code == current;
                if (sel || i == hov)
                    using (var p = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 1.5f, r.Width - 1, r.Height - 3), Theme.P(7)))
                    using (var b = new SolidBrush(sel ? Color.FromArgb(46, acc) : Theme.CardHover))
                        g.FillPath(b, p);
                int x = r.X + Theme.P(12);
                if (code == "")
                {
                    IconLib.Draw(g, "lucide:globe", new RectangleF(x, r.Y + (r.Height - Theme.P(18)) / 2f, Theme.P(18), Theme.P(18)), Theme.Text2);
                    x += Theme.P(30);
                }
                Theme.DrawText(g, LangButton.Label(code), Theme.PlainFont(10f, sel), sel ? Theme.Text : Theme.Text2,
                               new Rectangle(x, r.Y, r.Right - x - Theme.P(28), r.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                if (sel) IconLib.Draw(g, "lucide:check", new RectangleF(r.Right - Theme.P(26), r.Y + (r.Height - Theme.P(16)) / 2f, Theme.P(16), Theme.P(16)), acc);
            }
            using (var pen = new Pen(Theme.Border))
            {
                float dy = Pad + CellH + Gap / 2f;
                g.DrawLine(pen, Pad + Theme.P(8), dy, Width - Pad - Theme.P(8), dy);
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }
    }
}
