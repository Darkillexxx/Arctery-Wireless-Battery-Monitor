using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Arctery
{
    // A compact choice from a list: a field with the current value and a chevron; a click opens a dark list
    // (same look as the language picker). A null item in the list draws a divider.
    class DropDown : DarkControl
    {
        readonly string[] items;
        int sel;
        public event EventHandler Changed;
        DropList popup;
        DateTime popupClosedAt = DateTime.MinValue;

        public DropDown(string[] items, int selected)
        {
            this.items = items;
            sel = Math.Max(0, Math.Min(items.Length - 1, selected));
            Height = Theme.P(36);
            int w = Theme.P(120);
            foreach (var s in items) if (s != null) w = Math.Max(w, Theme.Measure(s, Theme.PlainFont(10f, true)).Width + Theme.P(64));
            Width = w;
            Cursor = Cursors.Hand;
            Focusable(AccessibleRole.ComboBox);
        }

        // setting it from code does not raise Changed
        public int Selected
        {
            get { return sel; }
            set
            {
                int v = Math.Max(0, Math.Min(items.Length - 1, value));
                if (v == sel) return;
                sel = v;
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                Invalidate();
            }
        }

        // Narrator reads the chosen value and hears when it changes
        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }

        class Acc : ControlAccessibleObject
        {
            readonly DropDown d;
            public Acc(DropDown d) : base(d) { this.d = d; }
            public override string Value { get { return d.items[d.sel]; } }
        }

        protected override void Activate() { OnClick(EventArgs.Empty); }

        // ↑ / ↓ change the value without opening the list
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            {
                int to = sel + (e.KeyCode == Keys.Down ? 1 : -1);
                while (to >= 0 && to < items.Length && items[to] == null) to += e.KeyCode == Keys.Down ? 1 : -1;
                if (to >= 0 && to < items.Length) Pick(to);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        void Pick(int i)
        {
            if (i == sel) return;
            sel = i;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (popup != null && !popup.IsDisposed) { popup.Close(); return; }
            if ((DateTime.Now - popupClosedAt).TotalMilliseconds < 200) return; // the click that has just closed the list
            popup = new DropList(items, sel, Width);
            popup.Picked += Pick;
            popup.FormClosed += (s, a) => { popup = null; popupClosedAt = DateTime.Now; Invalidate(); };
            var scr = PointToScreen(new Point(Width, Height + Theme.P(6)));
            var wa = Screen.FromPoint(scr).WorkingArea;
            int x = Math.Max(wa.Left + 8, Math.Min(scr.X - popup.Width, wa.Right - popup.Width - 8));
            int y = scr.Y;
            if (y + popup.Height > wa.Bottom - 8) y = Math.Max(wa.Top + 8, PointToScreen(Point.Empty).Y - popup.Height - Theme.P(6));
            popup.Location = new Point(x, y);
            popup.Show(FindForm());
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            bool open = popup != null && !popup.IsDisposed;
            FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.P(8),
                      hover || open ? Theme.CardHover : Theme.Field, open ? Theme.Accent : (hover ? Theme.BorderHi : Theme.Border));
            int x = Theme.P(14);
            Theme.DrawText(g, items[sel], Theme.PlainFont(10f, false), Theme.Text, new Rectangle(x, 0, Width - x - Theme.P(34), Height),
                           TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            IconLib.Draw(g, "lucide:chevron-down", new RectangleF(Width - Theme.P(28), (Height - Theme.P(16)) / 2f, Theme.P(16), Theme.P(16)), Theme.Text2);
            Dim(g);
        }
    }

    class DropList : Form
    {
        public event Action<int> Picked;
        readonly string[] items;
        readonly int current;
        int hov = -1;
        readonly DateTime shownAt = DateTime.Now;

        public DropList(string[] items, int current, int minWidth)
        {
            this.items = items;
            this.current = current;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Card;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            int w = minWidth;
            foreach (var s in items) if (s != null) w = Math.Max(w, Theme.Measure(s, Theme.PlainFont(10f, true)).Width + Theme.P(64));
            int h = Pad * 2;
            foreach (var s in items) h += s == null ? Gap : CellH;
            ClientSize = new Size(w, h);
        }

        int Pad { get { return Theme.P(6); } }
        int CellH { get { return Theme.P(34); } }
        int Gap { get { return Theme.P(9); } }

        Rectangle Cell(int i)
        {
            int y = Pad;
            for (int j = 0; j < i; j++) y += items[j] == null ? Gap : CellH;
            return new Rectangle(Pad, y, Width - Pad * 2, items[i] == null ? Gap : CellH);
        }

        int Hit(Point p)
        {
            for (int i = 0; i < items.Length; i++) if (items[i] != null && Cell(i).Contains(p)) return i;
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
            Close();
            if (Picked != null) Picked(h);
        }

        // ↑ / ↓ move through the list (past the dividers), Enter or Space picks
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter || keyData == Keys.Space)
            {
                if (hov >= 0) Pick(hov); else Close();
                return true;
            }
            if (keyData == Keys.Up || keyData == Keys.Down)
            {
                int step = keyData == Keys.Down ? 1 : -1;
                int to = (hov >= 0 ? hov : current) + step;
                while (to >= 0 && to < items.Length && items[to] == null) to += step;
                if (to >= 0 && to < items.Length && to != hov) { hov = to; Invalidate(); }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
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
            using (var pen = new Pen(Theme.Border))
            {
                for (int i = 0; i < items.Length; i++)
                {
                    var r = Cell(i);
                    if (items[i] == null)
                    {
                        g.DrawLine(pen, r.X + Theme.P(8), r.Y + r.Height / 2f, r.Right - Theme.P(8), r.Y + r.Height / 2f);
                        continue;
                    }
                    bool sel = i == current;
                    if (sel || i == hov)
                        using (var p = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 1.5f, r.Width - 1, r.Height - 3), Theme.P(7)))
                        using (var b = new SolidBrush(sel ? Color.FromArgb(46, acc) : Theme.CardHover))
                            g.FillPath(b, p);
                    int x = r.X + Theme.P(12);
                    Theme.DrawText(g, items[i], Theme.PlainFont(10f, sel), sel ? Theme.Text : Theme.Text2,
                                   new Rectangle(x, r.Y, r.Right - x - Theme.P(28), r.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    if (sel) IconLib.Draw(g, "lucide:check", new RectangleF(r.Right - Theme.P(26), r.Y + (r.Height - Theme.P(16)) / 2f, Theme.P(16), Theme.P(16)), acc);
                }
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }
    }
}
