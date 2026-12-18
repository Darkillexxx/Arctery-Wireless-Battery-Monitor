using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace Arctery
{
    // "Drop an image here" zone.
    class DropZone : DarkControl
    {
        public string ImagePath;
        public Action<string> Picked;
        bool dragOver;
        Bitmap thumb;
        string thumbPath;

        public DropZone()
        {
            AllowDrop = true;
            Height = Theme.P(104);
            Cursor = Cursors.Hand;
            Focusable(AccessibleRole.PushButton);   // Enter or Space opens the file dialog like a click
            AccessibleName = L.T("drop.title");
        }

        static bool IsImage(string f)
        {
            string ext = (Path.GetExtension(f) ?? "").ToLowerInvariant();
            return ext == ".png" || ext == ".ico" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif";
        }

        static string FirstFile(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0 || !IsImage(files[0])) return null;
            return files[0];
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            dragOver = FirstFile(e) != null;
            e.Effect = dragOver ? DragDropEffects.Copy : DragDropEffects.None;
            Invalidate();
            base.OnDragEnter(e);
        }

        protected override void OnDragLeave(EventArgs e)
        {
            dragOver = false;
            Invalidate();
            base.OnDragLeave(e);
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            dragOver = false;
            string f = FirstFile(e);
            if (f != null && Picked != null) Picked(f);
            Invalidate();
            base.OnDragDrop(e);
        }

        protected override void OnClick(EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = L.T("drop.dialog");
                dlg.Filter = L.T("drop.filter") + " (*.png;*.ico;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.ico;*.jpg;*.jpeg;*.bmp;*.gif";
                if (dlg.ShowDialog(FindForm()) == DialogResult.OK && Picked != null) Picked(dlg.FileName);
            }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var acc = Theme.Accent;
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            using (var p = Theme.Round(r, Theme.P(12)))
            {
                using (var b = new SolidBrush(dragOver ? Color.FromArgb(40, acc) : (hover ? Theme.CardHover : Theme.Field))) g.FillPath(b, p);
                using (var pen = new Pen(dragOver || hover ? acc : Theme.Text3, 1.3f))
                {
                    pen.DashStyle = DashStyle.Dash;
                    g.DrawPath(pen, p);
                }
            }
            int ix = Theme.P(22);
            int isz = Theme.P(48);
            int iy = (Height - isz) / 2;
            if (ImagePath != thumbPath)
            {
                if (thumb != null) thumb.Dispose();
                thumb = null;
                thumbPath = ImagePath;
                try
                {
                    if (!string.IsNullOrEmpty(ImagePath) && File.Exists(ImagePath))
                    {
                        if (ImagePath.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)) using (var ic = new Icon(ImagePath, 64, 64)) thumb = ic.ToBitmap();
                        else using (var img = Image.FromFile(ImagePath))
                        {
                            float k = 64f / Math.Max(img.Width, img.Height);
                            thumb = new Bitmap(img, Math.Max(1, (int)Math.Round(img.Width * k)), Math.Max(1, (int)Math.Round(img.Height * k)));
                        }
                    }
                }
                catch { }
            }
            if (thumb != null)
            {
                // keep the picture's proportions inside the square
                float k = isz / (float)Math.Max(thumb.Width, thumb.Height);
                float tw = thumb.Width * k, th = thumb.Height * k;
                g.DrawImage(thumb, ix + (isz - tw) / 2, iy + (isz - th) / 2, tw, th);
            }
            else IconLib.Draw(g, "lucide:image", new RectangleF(ix + Theme.P(8), iy + Theme.P(8), isz - Theme.P(16), isz - Theme.P(16)), dragOver ? acc : Theme.Text2);
            int tx = ix + isz + Theme.P(18);
            Theme.DrawText(g, dragOver ? L.T("drop.release") : (thumb != null ? L.T("drop.again") : L.T("drop.title")),
                           Theme.UiFont(10.5f, true), Theme.Text, new Rectangle(tx, iy + Theme.P(4), Width - tx - Theme.P(12), Theme.P(22)), TextFormatFlags.EndEllipsis);
            Theme.DrawText(g, L.T("drop.hint"), Theme.UiFont(9f, false), Theme.Text2,
                           new Rectangle(tx, iy + Theme.P(26), Width - tx - Theme.P(12), Theme.P(20)), TextFormatFlags.EndEllipsis);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && thumb != null) thumb.Dispose();
            base.Dispose(disposing);
        }
    }
}
