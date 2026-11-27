using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Arctery
{
    // Icon gallery: tiles in titled groups (Mice, Keyboards, …).
    class IconGrid : DarkControl
    {
        List<KeyValuePair<string, string[]>> groups = new List<KeyValuePair<string, string[]>>();
        readonly List<string> ids = new List<string>();
        readonly List<Rectangle> rects = new List<Rectangle>();
        readonly List<KeyValuePair<string, Rectangle>> heads = new List<KeyValuePair<string, Rectangle>>();
        string sel;
        int hov = -1;
        public Color Tint = Theme.Text;
        public event EventHandler Changed;

        public IconGrid()
        {
            Cursor = Cursors.Hand;
            Height = Theme.P(60);
            RepaintOnHover = false;
        }

        int Tile { get { return Theme.P(52); } }
        int Gap { get { return Theme.P(8); } }
        int Head { get { return Theme.P(30); } }
        int Cols { get { return Math.Max(1, (Width + Gap) / (Tile + Gap)); } }

        public void SetGroups(IEnumerable<KeyValuePair<string, string[]>> list)
        {
            groups = list.ToList();
            hov = -1;
            Arrange();
            Invalidate();
        }

        public string Selected
        {
            get { return sel; }
            set { sel = value; Invalidate(); }
        }

        void Arrange()
        {
            ids.Clear();
            rects.Clear();
            heads.Clear();
            int y = 0, cols = Cols;
            foreach (var gr in groups)
            {
                if (gr.Key != null)
                {
                    heads.Add(new KeyValuePair<string, Rectangle>(gr.Key, new Rectangle(0, y, Width, Head)));
                    y += Head;
                }
                for (int i = 0; i < gr.Value.Length; i++)
                {
                    ids.Add(gr.Value[i]);
                    rects.Add(new Rectangle((i % cols) * (Tile + Gap), y + (i / cols) * (Tile + Gap), Tile, Tile));
                }
                y += Math.Max(1, (gr.Value.Length + cols - 1) / cols) * (Tile + Gap);
            }
            int h = Math.Max(Tile, y - Gap) + 2;
            if (Height != h) Height = h;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Arrange();
        }

        public int Count { get { return ids.Count; } }
        public string IdAt(int i) { return ids[i]; }
        public Rectangle TileBounds(int i) { return rects[i]; }

        int Hit(Point p)
        {
            for (int i = 0; i < rects.Count; i++) if (rects[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hov)
            {
                // repaint just the two tiles, not the whole gallery
                if (hov >= 0) Invalidate(Rectangle.Inflate(rects[hov], 2, 2));
                hov = h;
                if (hov >= 0) Invalidate(Rectangle.Inflate(rects[hov], 2, 2));
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (hov >= 0 && hov < rects.Count) Invalidate(Rectangle.Inflate(rects[hov], 2, 2));
            hov = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h >= 0)
            {
                sel = ids[h];
                Invalidate();
                if (Changed != null) Changed(this, EventArgs.Empty);
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var acc = Theme.Accent;
            var clip = e.ClipRectangle;
            var hf = Theme.UiFont(8.5f, true);
            foreach (var h in heads)
                if (h.Value.IntersectsWith(clip))
                    Theme.DrawText(g, L.Upper(h.Key), hf, Theme.Text3,
                                   new Rectangle(Theme.P(2), h.Value.Y, Width, h.Value.Height - Theme.P(8)), TextFormatFlags.Bottom);
            float isz = Theme.P(26);
            for (int i = 0; i < ids.Count; i++)
            {
                var r = rects[i];
                if (!r.IntersectsWith(clip)) continue;    // only the visible part of a long gallery is drawn
                bool s = ids[i] == sel;
                var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
                FillRound(g, rf, Theme.P(10),
                          s ? Color.FromArgb(48, acc) : (i == hov ? Theme.CardHover : Theme.Field),
                          s ? acc : (i == hov ? Theme.BorderHi : Theme.Border));
                if (s)
                    using (var p = Theme.Round(RectangleF.Inflate(rf, -1, -1), Theme.P(9)))
                    using (var pen = new Pen(acc, 1.5f)) g.DrawPath(pen, p);
                Render.DrawMark(g, ids[i], null, null, new RectangleF(r.X + (r.Width - isz) / 2f, r.Y + (r.Height - isz) / 2f, isz, isz),
                                s ? Color.White : (i == hov ? Theme.Text : Tint));
            }
        }
    }
}
