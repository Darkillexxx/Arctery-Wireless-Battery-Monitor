using System;
using System.Drawing;

namespace Arctery
{
    // Hand-drawn bold digits, 7 px tall, for 16–20 px tray icons: every stroke sits exactly on the pixel grid,
    // so the number stays sharp where a vector font turns into a grey blur.
    static class PixelFont
    {
        public const int Height = 7;

        static readonly string[][] glyphs =
        {
            new[] { ".###.", "##.##", "##.##", "##.##", "##.##", "##.##", ".###." },   // 0
            new[] { ".##", "###", ".##", ".##", ".##", ".##", ".##" },                  // 1
            new[] { ".###.", "##.##", "...##", "..##.", ".##..", "##...", "#####" },   // 2
            new[] { "####.", "...##", "...##", ".###.", "...##", "...##", "####." },   // 3
            new[] { "##.##", "##.##", "##.##", "#####", "...##", "...##", "...##" },   // 4
            new[] { "#####", "##...", "####.", "...##", "...##", "##.##", ".###." },   // 5
            new[] { ".###.", "##...", "####.", "##.##", "##.##", "##.##", ".###." },   // 6
            new[] { "#####", "...##", "..##.", "..##.", ".##..", ".##..", ".##.." },   // 7
            new[] { ".###.", "##.##", "##.##", ".###.", "##.##", "##.##", ".###." },   // 8
            new[] { ".###.", "##.##", "##.##", ".####", "...##", "...##", ".###." },   // 9
        };
        static readonly string[] dash = { "....", "....", "....", "####", "....", "....", "...." };

        static string[] Glyph(char ch)
        {
            if (ch >= '0' && ch <= '9') return glyphs[ch - '0'];
            return dash;
        }

        public static int Width(string text)
        {
            int w = 0;
            foreach (char ch in text) w += Glyph(ch)[0].Length + 1;
            return Math.Max(0, w - 1);
        }

        // centered horizontally in box, top-aligned
        public static void Draw(Graphics g, string text, Rectangle box, Color c)
        {
            if (string.IsNullOrEmpty(text)) return;
            int x = box.X + (box.Width - Width(text)) / 2;
            var old = g.SmoothingMode;
            var oldOff = g.PixelOffsetMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            using (var b = new SolidBrush(c))
                foreach (char ch in text)
                {
                    var gl = Glyph(ch);
                    for (int r = 0; r < gl.Length; r++)
                        for (int col = 0; col < gl[r].Length; col++)
                            if (gl[r][col] == '#') g.FillRectangle(b, x + col, box.Y + r, 1, 1);
                    x += gl[0].Length + 1;
                }
            g.SmoothingMode = old;
            g.PixelOffsetMode = oldOff;
        }
    }
}
