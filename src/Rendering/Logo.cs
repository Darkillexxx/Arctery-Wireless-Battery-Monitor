using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace Arctery
{
    // The app mark: a charge gauge — arcs that fill up like a battery, with a bolt in the middle
    // (a dot in the 16–32 px frames, where a bolt would blur into a smudge).
    // It comes from assets/Arctery.ico (built into the exe, hand-made frames from 16 to 256 px), so the window,
    // tray, sidebar and About page show exactly the same picture as the exe in Explorer.
    static class Logo
    {
        static readonly Dictionary<int, Bitmap> cache = new Dictionary<int, Bitmap>();

        static Icon Load(int size)
        {
            using (var s = typeof(Logo).Assembly.GetManifestResourceStream("app.ico"))
                return new Icon(s, new Size(size, size));
        }

        public static Icon AsIcon(int size)
        {
            try { return Load(size); }
            catch (Exception ex) { Log.Write("Logo: " + ex.Message); return SystemIcons.Application; }
        }

        // 16–24 px: the simplified frames from the .ico; larger: the 256 px picture (assets/logo.png), scaled down
        static Bitmap Frame(int size)
        {
            Bitmap b;
            lock (cache)
            {
                if (cache.TryGetValue(size, out b)) return b;
                try
                {
                    if (size <= 24) using (var ic = Load(size)) b = ic.ToBitmap();
                    else
                        using (var s = typeof(Logo).Assembly.GetManifestResourceStream("logo.png"))
                        using (var tmp = new Bitmap(s))
                            b = new Bitmap(tmp);    // a copy: GDI+ needs the source stream for the bitmap's whole life otherwise
                }
                catch (Exception ex) { Log.Write("Logo: " + ex.Message); b = null; }
                cache[size] = b;
                return b;
            }
        }

        public static void Draw(Graphics g, RectangleF box)
        {
            int side = (int)Math.Round(Math.Min(box.Width, box.Height));
            var b = Frame(side <= 24 ? side : 256);
            if (b == null) return;
            var old = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(b, box.X + (box.Width - side) / 2f, box.Y + (box.Height - side) / 2f, side, side);
            g.InterpolationMode = old;
        }
    }
}
