using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Arctery
{
    // ================================================================== theme

    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(13, 14, 17);
        public static readonly Color Side = Color.FromArgb(18, 19, 23);
        public static readonly Color Card = Color.FromArgb(25, 26, 31);
        public static readonly Color CardHover = Color.FromArgb(31, 32, 38);
        public static readonly Color CardSel = Color.FromArgb(35, 36, 43);
        public static readonly Color Field = Color.FromArgb(17, 18, 22);
        public static readonly Color Border = Color.FromArgb(40, 41, 49);
        public static readonly Color BorderHi = Color.FromArgb(58, 60, 70);
        public static readonly Color Text = Color.FromArgb(241, 242, 245);
        public static readonly Color Text2 = Color.FromArgb(160, 163, 174);
        public static readonly Color Text3 = Color.FromArgb(130, 133, 145); // ≥ 4.5:1 on the background (WCAG AA)

        public static Color Accent { get { return TrayApp.AccentColor(); } }

        static float scale = -1;
        public static float S
        {
            get
            {
                if (scale < 0) using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
                return scale;
            }
        }

        public static int P(float v) { return (int)Math.Round(v * S); }

        static string family, display;
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        static bool HasFont(string name)
        {
            var f = Render.TryFamily(name);
            if (f == null) return false;
            f.Dispose();
            return true;
        }

        // Arabic, Hebrew, Korean and Chinese: "Segoe UI" has font fallback, the Variable font not always
        static bool PlainSegoe { get { string c = L.Current; return c == "ar" || c == "he" || c == "ko" || c == "zh"; } }

        static string Family
        {
            get
            {
                if (PlainSegoe) return "Segoe UI";
                if (family == null) family = HasFont("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
                return family;
            }
        }

        static string DisplayFamily
        {
            get
            {
                if (PlainSegoe) return "Segoe UI";
                if (display == null) display = HasFont("Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI";
                return display;
            }
        }

        public static Font UiFont(float pt, bool bold)
        {
            return Get(Family, pt, bold);
        }

        // for language names in their own script — "Segoe UI" has font fallback for every alphabet
        public static Font PlainFont(float pt, bool bold)
        {
            return Get("Segoe UI", pt, bold);
        }

        public static Font DisplayFont(float pt, bool bold)
        {
            return Get(DisplayFamily, pt, bold);
        }

        static Font Get(string fam, float pt, bool bold)
        {
            string k = fam + "|" + pt + "|" + bold;
            Font f;
            if (!fonts.TryGetValue(k, out f))
            {
                f = new Font(fam, pt, bold ? FontStyle.Bold : FontStyle.Regular);
                fonts[k] = f;
            }
            return f;
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            return PanelRenderer.RoundRect(r, rad);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            return PanelRenderer.Mix(a, b, t);
        }

        public static void DrawText(Graphics g, string t, Font f, Color c, Rectangle r, TextFormatFlags flags)
        {
            // Arabic and Hebrew: right-to-left reading order, so Latin insertions (Windows, G HUB) stay in place
            if (L.IsRtl) flags |= TextFormatFlags.RightToLeft;
            TextRenderer.DrawText(g, t, f, r, c, flags | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        // Measure with the same font quality the controls paint with (ClearType). Without a device context
        // GDI measures with the default quality, and for Segoe UI Variable that comes out noticeably wider
        // than the drawn text — buttons got extra space on the right.
        static Bitmap measureBmp;
        static Graphics measureG;
        static readonly object measureLock = new object();

        public static Size Measure(string t, Font f)
        {
            lock (measureLock)
            {
                if (measureG == null)
                {
                    measureBmp = new Bitmap(1, 1);
                    measureG = Graphics.FromImage(measureBmp);
                    measureG.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                }
                return TextRenderer.MeasureText(measureG, t, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        // the old way, kept for the diagnostics report
        public static Size MeasureNoDc(string t, Font f)
        {
            return TextRenderer.MeasureText(t, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string idList);

        static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

        // Dark window title bar, caption/border color and rounded corners (Windows 11; Windows 10 gets only the dark title bar).
        public static void ApplyWindow(IntPtr h, Color caption, bool round)
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4);
                int cap = ColorRef(caption);
                DwmSetWindowAttribute(h, 35, ref cap, 4);
                int border = ColorRef(Border);
                DwmSetWindowAttribute(h, 34, ref border, 4);
                if (round)
                {
                    int pref = 2;
                    DwmSetWindowAttribute(h, 33, ref pref, 4);
                }
            }
            catch { }
        }

        public static void DarkScroll(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }
    }
}
