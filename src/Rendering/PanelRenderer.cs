using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;

namespace Arctery
{
    // ------------------------------------------------------------------ drawing the wide bar

    class PanelCell
    {
        public string Key;
        public int X, W;
        public string Tip;
    }

    static class PanelRenderer
    {
        public static string ValueText(DeviceState d)
        {
            if (!d.Connected) return "—";
            if (d.Percent < 0) return "?";
            return d.Percent + (TrayApp.Settings.PanelPercentSign ? "%" : "");
        }

        // The bar is redrawn every animation frame; the tooltip text (with its time estimate) only when it can change.
        static readonly Dictionary<string, KeyValuePair<string, string>> tipCache = new Dictionary<string, KeyValuePair<string, string>>();
        static string CachedTip(DeviceState d)
        {
            string sig = d.Percent + "|" + d.Charging + "|" + d.Connected + "|" + d.Name + "|" + L.Version + "|" + DateTime.Now.ToString("yyMMddHHmm");
            KeyValuePair<string, string> c;
            if (tipCache.TryGetValue(d.Key, out c) && c.Key == sig) return c.Value;
            string tip = TipText(d);
            tipCache[d.Key] = new KeyValuePair<string, string>(sig, tip);
            return tip;
        }

        // Tooltip over the bar: "Mouse — 72%", below — charging or time left (if known).
        public static string TipText(DeviceState d)
        {
            string name = TrayApp.ShortName(d);
            if (!d.Connected) return name + "\n" + L.Cap(L.T("st.notconnected"));
            if (d.Percent < 0) return name + "\n" + L.Cap(L.T("st.nodata"));
            string head = name + L.Comma + d.Percent + "%";
            string est = History.Estimate(d);
            if (d.Charging) return head + "\n" + L.Cap(L.T("st.charging")) + (est != null ? L.Comma + L.F("st.tofull", est) : "");
            return est != null ? head + "\n" + L.Cap(L.F("st.left", est)) : head;
        }

        // bg == Color.Empty — transparent background (for the taskbar), otherwise filled (for the preview in settings).
        // phase 0..1 — charging animation phase (a highlight runs over the filled part).
        public static Bitmap Draw(List<DeviceState> list, int h, float s, int hover, bool light, Color bg, float phase, out List<PanelCell> cells)
        {
            var st = TrayApp.Settings;
            string size = st.PanelSize ?? "normal";
            string barMode = size == "compact" ? "none" : (st.PanelBar ?? "bar");
            bool showBar = barMode != "none";

            float glyph, em, barW, pad, gap, barH;
            if (size == "compact") { glyph = 16 * s; em = 14 * s; barW = 0; pad = 5 * s; gap = 5 * s; barH = 0; }
            else if (size == "large") { glyph = 26 * s; em = (showBar ? 17f : 19f) * s; barW = 44 * s; pad = 8 * s; gap = 7 * s; barH = Math.Max(3f, 5 * s); }
            else { glyph = 22 * s; em = (showBar ? 15f : 17f) * s; barW = 36 * s; pad = 7 * s; gap = 6 * s; barH = Math.Max(3f, 4 * s); }
            // do not exceed the taskbar height
            float maxGlyph = h - 8 * s;
            if (glyph > maxGlyph) { float k = maxGlyph / glyph; glyph *= k; em *= k; barW *= k; }
            float cellGap = 2 * s;

            Color fg = light ? Color.FromArgb(20, 20, 20) : Color.White;
            var fam = Render.TextFamily;
            int low = st.LowThreshold;

            cells = new List<PanelCell>();
            var texts = new List<string>();
            var widths = new List<float>();
            float x = 0;
            using (var mb = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(mb))
            using (var font = new Font(fam, em, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                foreach (var d in list)
                {
                    string t = ValueText(d);
                    texts.Add(t);
                    float tw = mg.MeasureString(t, font, PointF.Empty, StringFormat.GenericTypographic).Width;
                    float textW = Math.Max(tw, showBar ? barW : 0);
                    widths.Add(textW);
                    // the bolt is a badge on the device icon and takes no space: cells are equal, the bar does not "jump"
                    float w = pad + glyph + gap + textW + pad;
                    var c = new PanelCell();
                    c.Key = d.Key;
                    c.X = (int)Math.Round(x);
                    c.W = (int)Math.Ceiling(w);
                    c.Tip = CachedTip(d);
                    cells.Add(c);
                    x += w + cellGap;
                }
            }
            int width = Math.Max(1, (int)Math.Ceiling(x - cellGap));

            var bmp = new Bitmap(width, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            using (var font = new Font(fam, em, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(bg == Color.Empty ? Color.FromArgb(1, 0, 0, 0) : bg); // an almost transparent background catches the mouse

                RectangleF digits;
                using (var p = new GraphicsPath())
                {
                    p.AddString("0%", fam, (int)FontStyle.Bold, em, PointF.Empty, StringFormat.GenericTypographic);
                    digits = p.GetBounds();
                }
                float blockH = digits.Height + (showBar ? 4 * s + barH : 0);
                float top = (float)Math.Round((h - blockH) / 2);

                for (int i = 0; i < list.Count; i++)
                {
                    var d = list[i];
                    var c = cells[i];
                    var ds = st.Peek(d.Key);
                    Color lvl = Render.LevelColor(d.Connected ? d.Percent : -1, low, light);
                    Color num = lvl;
                    if (d.Connected && d.Percent >= 0)
                    {
                        if (st.PanelNumberColor == "white") num = fg;
                        else if (st.PanelNumberColor == "accent") num = TrayApp.AccentColor();
                        else
                        {
                            Color own;
                            if (TrayApp.TryParseHex(st.PanelNumberColor, out own)) num = own;
                        }
                    }

                    if (i == hover)
                    {
                        using (var br = new SolidBrush(Color.FromArgb(light ? 22 : 30, light ? Color.Black : Color.White)))
                        using (var path = RoundRect(new RectangleF(c.X, 3 * s, c.W, h - 6 * s), 5 * s))
                            g.FillPath(br, path);
                    }

                    float gx = c.X + pad;
                    Color iconColor = TrayApp.IconColorFor(ds, d.Percent, d.Connected, light);
                    Render.DrawMark(g, TrayApp.IconFor(ds, d.Kind), ds.CustomImage, ds.CustomText,
                                    new RectangleF(gx, (h - glyph) / 2f, glyph, glyph), iconColor);

                    float tx = gx + glyph + gap;
                    using (var br = new SolidBrush(num))
                        g.DrawString(texts[i], font, br, (float)Math.Round(tx - digits.X), top - digits.Y, StringFormat.GenericTypographic);

                    float textW = widths[i];
                    if (showBar)
                    {
                        float by = (float)Math.Round(top + digits.Height + 4 * s);
                        float bw = Math.Max(barW, textW);
                        int pct = d.Connected ? Math.Max(0, Math.Min(100, d.Percent)) : 0;
                        bool anim = d.Charging && d.Connected && st.PanelAnimate && pct < 100;
                        DrawBar(g, new RectangleF(tx, by, bw, barH), pct, barMode == "battery", lvl,
                                Color.FromArgb(light ? 45 : 60, fg), anim, phase, s);
                    }

                    if (d.Charging && d.Connected)
                    {
                        // green bolt in the bottom-right corner of the device icon, with a "cut-out" in the taskbar color
                        float side = Math.Max(9 * s, glyph * 0.66f);
                        float gy = (h - glyph) / 2f;
                        var box = new RectangleF(gx + glyph - side * 0.62f, gy + glyph - side * 0.78f, side, side);
                        Color halo = light ? Color.FromArgb(240, 238, 238, 238) : Color.FromArgb(240, 28, 28, 30);
                        IconLib.Bolt(g, box, Render.ChargeColor(light), Math.Max(2.5f, 2.6f * s), halo);
                    }
                }
            }
            return bmp;
        }

        // Charge bar. While charging, a light highlight runs over the filled part
        // from left to right — like on phones.
        public static void DrawBar(Graphics g, RectangleF r, int pct, bool segmented, Color lvl, Color track, bool anim, float phase, float s)
        {
            float barH = r.Height;
            if (segmented)
            {
                int segs = 5;
                float sg = Math.Max(1f, 2 * s);
                float sw = (r.Width - sg * (segs - 1)) / segs;
                int filled = pct <= 0 ? 0 : Math.Max(1, (int)Math.Ceiling(pct / 20.0));
                for (int k = 0; k < segs; k++)
                {
                    Color c = k < filled ? lvl : track;
                    // while charging the next segment pulses smoothly
                    if (anim && k == Math.Min(filled, segs - 1) && filled < segs)
                    {
                        double a = 0.5 - 0.5 * Math.Cos(phase * Math.PI * 2);
                        c = Mix(track, lvl, (float)a);
                    }
                    using (var br = new SolidBrush(c))
                    using (var path = RoundRect(new RectangleF(r.X + k * (sw + sg), r.Y, sw, barH), Math.Min(barH / 2, 1.5f * s)))
                        g.FillPath(br, path);
                }
                return;
            }

            using (var br = new SolidBrush(track))
            using (var path = RoundRect(r, barH / 2))
                g.FillPath(br, path);
            float fw = pct > 0 ? Math.Max(barH, r.Width * pct / 100f) : 0;
            if (fw <= 0) return;
            var fr = new RectangleF(r.X, r.Y, fw, barH);
            using (var br = new SolidBrush(lvl))
            using (var path = RoundRect(fr, barH / 2))
            {
                g.FillPath(br, path);

                // Charging: a light highlight runs left to right over the filled part only.
                // It fully enters from the left edge and leaves past the right one — the loop restart is invisible.
                if (anim && fw > barH * 1.5f)
                {
                    const float run = 0.8f; // the rest of the time — a short pause
                    if (phase < run)
                    {
                        float t = phase / run;
                        float bw = Math.Max(8 * s, Math.Min(fw * 0.45f, 40 * s));
                        float bx = r.X - bw + (fw + bw) * t;
                        var hr = new RectangleF(bx, r.Y, bw, barH);
                        Color hi = Mix(lvl, Color.White, 0.65f);
                        using (var lg = new LinearGradientBrush(new RectangleF(bx - 1, r.Y, bw + 2, barH), Color.Transparent, Color.Transparent, LinearGradientMode.Horizontal))
                        {
                            var cb = new ColorBlend(3);
                            cb.Colors = new[] { Color.FromArgb(0, hi), Color.FromArgb(210, hi), Color.FromArgb(0, hi) };
                            cb.Positions = new[] { 0f, 0.5f, 1f };
                            lg.InterpolationColors = cb;
                            var gs = g.Save();
                            g.SetClip(path, CombineMode.Intersect);
                            g.FillRectangle(lg, hr);
                            g.Restore(gs);
                        }
                    }
                }
            }
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
