using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Arctery
{
    // ------------------------------------------------------------------ drawing icons

    static class Render
    {
        static FontFamily glyphFamily;
        static bool glyphChecked;
        static FontFamily textFamily;
        static readonly Dictionary<string, Bitmap> imageCache = new Dictionary<string, Bitmap>();

        // Taskbar theme: read the registry once, then only when the Windows theme changes.
        static bool light;
        static bool lightKnown;
        public static int ThemeVersion;

        public static FontFamily GlyphFamily
        {
            get
            {
                if (!glyphChecked)
                {
                    glyphChecked = true;
                    // without enumerating all system fonts: just try to create the one we need (instant)
                    glyphFamily = TryFamily("Segoe Fluent Icons") ?? TryFamily("Segoe MDL2 Assets");
                }
                return glyphFamily;
            }
        }

        public static FontFamily TryFamily(string name)
        {
            try
            {
                var f = new FontFamily(name);
                if (f.Name == name) return f;
                f.Dispose();
            }
            catch { }
            return null;
        }

        public static FontFamily TextFamily
        {
            get
            {
                if (textFamily == null)
                {
                    try { textFamily = new FontFamily("Segoe UI"); }
                    catch { textFamily = FontFamily.GenericSansSerif; }
                }
                return textFamily;
            }
        }

        public static string KindIcon(DevKind k)
        {
            switch (k)
            {
                case DevKind.Mouse: return "mouse";
                case DevKind.Keyboard: return "keyboard";
                case DevKind.Headset: return "headset";
                case DevKind.Gamepad: return "gamepad";
                case DevKind.Speaker: return "speaker";
                default: return "device";
            }
        }

        static string Glyph(string icon)
        {
            int cp;
            if (icon == null || !IconLib.FluentGlyphs.TryGetValue(icon, out cp)) cp = 0xE772;
            return ((char)cp).ToString();
        }

        public static bool LightTaskbar()
        {
            if (!lightKnown)
            {
                lightKnown = true;
                light = ReadLightTaskbar();
            }
            return light;
        }

        public static void ThemeChanged()
        {
            bool now = ReadLightTaskbar();
            if (now != light || !lightKnown)
            {
                light = now;
                lightKnown = true;
                ThemeVersion++;
            }
        }

        static bool ReadLightTaskbar()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        // Color by charge level (darker shades for a light taskbar).
        public static Color LevelColor(int pct, int low, bool lightBg)
        {
            if (pct < 0) return lightBg ? Color.FromArgb(120, 120, 120) : Color.FromArgb(150, 150, 150);
            // Three colors, like phones and vendors' own indicators: green while all is well, yellow "charge soon"
            // for the last 10% above the low level, red at the low level (20%, the "low battery" warning) and below.
            if (pct <= low) return lightBg ? Color.FromArgb(0xD3, 0x2F, 0x2F) : Color.FromArgb(0xFF, 0x55, 0x4A);
            if (pct <= low + 10) return lightBg ? Color.FromArgb(0xA0, 0x7A, 0x00) : Color.FromArgb(0xFF, 0xD6, 0x3A);
            return lightBg ? Color.FromArgb(0x1E, 0x8E, 0x3E) : Color.FromArgb(0x4C, 0xDB, 0x6A);
        }

        public static Color ChargeColor(bool lightBg)
        {
            return lightBg ? Color.FromArgb(0x16, 0x8A, 0x3A) : Color.FromArgb(0x3D, 0xDC, 0x84);
        }

        static Bitmap LoadImage(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            Bitmap bmp;
            if (imageCache.TryGetValue(path, out bmp)) return bmp;
            try
            {
                if (path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                {
                    using (var ic = new Icon(path, 64, 64)) bmp = ic.ToBitmap();
                }
                else
                {
                    // keep a small copy only: a photo of several megapixels would otherwise stay in memory just to be drawn at 16–48 px
                    using (var img = Image.FromFile(path))
                    {
                        float k = Math.Min(1f, 128f / Math.Max(img.Width, img.Height));
                        int w = Math.Max(1, (int)Math.Round(img.Width * k)), h = Math.Max(1, (int)Math.Round(img.Height * k));
                        bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                        using (var g = Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(img, 0, 0, w, h);
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("Image: " + ex.Message); bmp = null; }
            imageCache[path] = bmp;
            return bmp;
        }

        public static void ForgetImage(string path)
        {
            if (path != null) imageCache.Remove(path);
        }

        // Draws text as large as possible inside box, centered, snapped to the pixel grid (crisp at 16–24 px).
        // sx < 1 — squeeze horizontally a little so the digits come out taller.
        public static void DrawTextFit(Graphics g, string text, FontFamily fam, FontStyle st, RectangleF box, Color c, float sx = 1f)
        {
            if (string.IsNullOrEmpty(text) || box.Width < 1 || box.Height < 1) return;
            RectangleF b;
            using (var p = new GraphicsPath())
            {
                p.AddString(text, fam, (int)st, 100f, PointF.Empty, StringFormat.GenericTypographic);
                b = p.GetBounds();
            }
            if (b.Width <= 0 || b.Height <= 0) return;
            float k = Math.Min(box.Width / (b.Width * sx), box.Height / b.Height);
            float em = 100f * k;
            float x = (float)Math.Round(box.X + (box.Width - b.Width * k * sx) / 2 - b.X * k * sx);
            float y = (float)Math.Round(box.Y + (box.Height - b.Height * k) / 2 - b.Y * k);
            using (var f = new Font(fam, em, st, GraphicsUnit.Pixel))
            using (var br = new SolidBrush(c))
            {
                if (Math.Abs(sx - 1f) < 0.001f)
                {
                    g.DrawString(text, f, br, x, y, StringFormat.GenericTypographic);
                }
                else
                {
                    var state = g.Save();
                    g.TranslateTransform(x, y);
                    g.ScaleTransform(sx, 1f);
                    g.DrawString(text, f, br, 0, 0, StringFormat.GenericTypographic);
                    g.Restore(state);
                }
            }
        }

        // Device icon: vector icon (Lucide/Tabler), Windows glyph, custom image or custom text.
        public static void DrawMark(Graphics g, string icon, string customImage, string customText, RectangleF box, Color fg)
        {
            if (icon == "custom")
            {
                var img = LoadImage(customImage);
                if (img != null)
                {
                    // fit inside the box keeping the picture's proportions: a wide logo is not squashed into a square
                    float k = Math.Min(box.Width / img.Width, box.Height / img.Height);
                    float w = img.Width * k, h = img.Height * k;
                    g.DrawImage(img, box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
                    return;
                }
                icon = "lucide:bluetooth";
            }
            if (icon == "text")
            {
                string t = (customText ?? "").Trim();
                if (t.Length > 0)
                {
                    DrawTextFit(g, t.Length > 2 ? t.Substring(0, 2) : t, TextFamily, FontStyle.Bold, box, fg);
                    return;
                }
                icon = "lucide:bluetooth";
            }
            if (IconLib.IsVector(icon))
            {
                IconLib.Draw(g, icon, box, fg);
                return;
            }
            string name = icon != null && icon.StartsWith("fluent:") ? icon.Substring(7) : icon;
            if (GlyphFamily != null) DrawTextFit(g, Glyph(name), GlyphFamily, FontStyle.Regular, box, fg);
            else IconLib.Draw(g, "lucide:bluetooth", box, fg);
        }

        // In a tiny tray icon every pixel counts: vector icons are drawn slightly larger than the box
        // (their own 24-grid margin is cut off) and with a heavier stroke.
        static void DrawMarkFull(Graphics g, string icon, string customImage, string customText, RectangleF box, Color fg, bool small)
        {
            if (IconLib.IsVector(icon))
            {
                float grow = Math.Min(box.Width, box.Height) * 0.1f;
                var big = RectangleF.Inflate(box, grow, grow);
                big.Y = box.Y + (box.Height - big.Height) / 2f + (small ? 0.5f : 0);
                IconLib.Draw(g, icon, big, fg, small ? 1.45f : 1.25f);
                return;
            }
            DrawMark(g, icon, customImage, customText, box, fg);
        }

        static string NumberText(int pct, bool connected)
        {
            if (!connected || pct < 0) return "–";
            return pct.ToString(CultureInfo.InvariantCulture);
        }

        // style: combo — device icon on top + large percent below (default)
        // number — large percent only
        // ring — charge ring with the icon inside
        public static Bitmap Draw(int size, string style, string icon, string customImage, string customText,
                                  int pct, bool charging, bool connected, bool lightBg, int low)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                Color fg = lightBg ? Color.FromArgb(20, 20, 20) : Color.White;
                if (!connected) fg = Color.FromArgb(150, fg);
                Color lvl = connected ? LevelColor(pct, low, lightBg) : LevelColor(-1, low, lightBg);
                Color chg = ChargeColor(lightBg);
                string num = NumberText(pct, connected);
                // "100" is wider than two digits — give it the full width
                float pad = num.Length >= 3 ? 0 : Math.Max(1f, size / 16f);

                if (style == "number")
                {
                    var box = new RectangleF(0, 0, size, size);
                    if (charging && connected)
                    {
                        float bar = Math.Max(2f, (float)Math.Round(size / 9f));
                        box = new RectangleF(0, 0, size, size - bar - 1);
                        using (var br = new SolidBrush(chg)) g.FillRectangle(br, 0, size - bar, size, bar);
                    }
                    DrawTextFit(g, num, TextFamily, FontStyle.Bold, box, lvl, num.Length >= 3 ? 0.8f : 0.86f);
                }
                else if (style == "ring")
                {
                    bool small = size <= 20;
                    float th = small ? 2f : Math.Max(2f, size / 7f);    // 2 px on whole pixels — a crisp ring at 16–20 px
                    var r = new RectangleF(th / 2, th / 2, size - th, size - th);
                    using (var p = new Pen(Color.FromArgb(lightBg ? 55 : 75, fg), th)) g.DrawEllipse(p, r);
                    if (pct > 0 && connected)
                        using (var p = new Pen(charging ? chg : lvl, th)) g.DrawArc(p, r, -90, 360f * Math.Min(pct, 100) / 100f);
                    // the icon keeps clear of the ring: a square inside the hole with at least ~1.5 px of air around it
                    float hole = size - 2 * th;
                    float side = (float)Math.Floor(small ? hole - 3 : hole * 0.74f);
                    var inner = new RectangleF((size - side) / 2f, (size - side) / 2f, side, side);
                    if (IconLib.IsVector(icon)) IconLib.Draw(g, icon, inner, fg, small ? 1.4f : 1.25f);
                    else DrawMark(g, icon, customImage, customText, inner, fg);
                }
                else // combo
                {
                    bool small = size <= 20;
                    // small tray icons (16–20 px, 100–125 % scaling): pixel digits — vector text that small is thin and blurry
                    float digitsH = small ? PixelFont.Height : (float)Math.Round(size * 0.5f);
                    float gap = small ? 1 : (size >= 24 ? 1 : 0);
                    float topH = size - digitsH - gap;
                    var top = new RectangleF(0, 0, size, topH);
                    if (charging && connected)
                    {
                        // icon on the left, bolt on the right
                        float half = (float)Math.Floor(size / 2f);
                        DrawMarkFull(g, icon, customImage, customText, new RectangleF(0, 0, half + 1, topH), fg, small);
                        IconLib.Bolt(g, new RectangleF(half, 0, size - half, topH), chg);
                    }
                    else
                    {
                        DrawMarkFull(g, icon, customImage, customText, top, fg, small);
                    }
                    if (small)
                        PixelFont.Draw(g, num, new Rectangle(0, size - PixelFont.Height, size, PixelFont.Height), lvl);
                    else
                        DrawTextFit(g, num, TextFamily, FontStyle.Bold, new RectangleF(pad, topH + gap, size - 2 * pad, digitsH), lvl, 0.92f);
                }
            }
            return bmp;
        }
    }
}
