using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Arctery
{
    // Vector icons (Material Symbols, Phosphor, Fluent UI, Pictogrammers, Lucide, Tabler) + Windows system glyphs
    // (Segoe Fluent / MDL2, used by older settings). Each icon is parsed once and cached as a GraphicsPath on a 24×24 grid.
    static partial class IconLib
    {
        // Segoe Fluent Icons / Segoe MDL2 Assets glyphs (present in Windows 10 and 11).
        public static readonly Dictionary<string, int> FluentGlyphs = new Dictionary<string, int>
        {
            { "mouse", 0xE962 },
            { "keyboard", 0xE765 },
            { "headset", 0xE7F6 },
            { "headset2", 0xE95B },
            { "gamepad", 0xE7FC },
            { "speaker", 0xE7F5 },
            { "phone", 0xE8EA },
            { "pen", 0xEDC6 },
            { "bluetooth", 0xE702 },
            { "device", 0xE772 },
            { "laptop", 0xE7F8 },
            { "tv", 0xE7F4 },
            { "webcam", 0xE8B8 },
            { "mic", 0xE720 },
            { "audio", 0xE8D6 },
            { "camera", 0xE722 },
            { "usb", 0xE88E },
            { "wifi", 0xE701 },
            { "power", 0xE7E8 },
            { "bolt", 0xE945 },
            { "home", 0xE80F },
            { "star", 0xE734 },
            { "heart", 0xEB51 },
            { "health", 0xE95E },
            { "lock", 0xE72E },
            { "world", 0xE909 },
            { "moon", 0xE708 },
            { "sun", 0xE706 },
            { "cloud", 0xE753 },
            { "person", 0xE77B },
            { "people", 0xE716 },
            { "color", 0xE790 },
            { "education", 0xE7BE },
            { "calculator", 0xE8EF },
            { "puzzle", 0xEA86 },
            { "location", 0xE81D }
        };


        // Icon for a device with the Auto icon, in the chosen default set.
        public static string ForKind(string pack, DevKind kind)
        {
            int k = kind == DevKind.Mouse ? 0 : kind == DevKind.Keyboard ? 1 : kind == DevKind.Headset ? 2 :
                    kind == DevKind.Gamepad ? 3 : kind == DevKind.Speaker ? 4 : 5;
            switch (pack)
            {
                case "fluent": return "fluent:" + Render.KindIcon(kind);
                case "materialf": return new[] { "materialf:mouse", "materialf:keyboard", "materialf:headphones", "materialf:sports_esports", "materialf:speaker", "materialf:bluetooth" }[k];
                case "material": return new[] { "material:mouse", "material:keyboard", "material:headphones", "material:sports_esports", "material:speaker", "material:bluetooth" }[k];
                case "phosphor": return new[] { "phosphor:mouse-simple", "phosphor:keyboard", "phosphor:headphones", "phosphor:game-controller", "phosphor:speaker-hifi", "phosphor:bluetooth" }[k];
                case "tabler": return new[] { "tabler:mouse", "tabler:keyboard", "tabler:headphones", "tabler:device-gamepad-2", "tabler:device-speaker", "tabler:bluetooth" }[k];
                default: return new[] { "lucide:mouse", "lucide:keyboard", "lucide:headphones", "lucide:gamepad-2", "lucide:speaker", "lucide:bluetooth" }[k];
            }
        }

        // A 16–20 px tray icon has no room for outlines: they come out as grey hairlines. There the icon is swapped
        // for its filled version from the same set; icons without one (Lucide, some others) become the filled
        // Material icon for the device kind. Other icons (symbols) keep their outline, drawn with a heavier line.
        public static string Tiny(string id, DevKind kind)
        {
            if (!IsVector(id)) return id;
            int c = id.IndexOf(':');
            string pack = id.Substring(0, c), name = id.Substring(c + 1);
            string filled = null;
            if (pack == "material") filled = "materialf:" + name;
            else if (pack == "phosphor") filled = "phosphorf:" + name;
            else if (pack == "fluentui") filled = "fluentuif:" + name;
            else if (pack == "tabler") filled = "tablerf:" + name;
            else if (pack == "mdi" && name.EndsWith("-outline")) filled = "mdi:" + name.Substring(0, name.Length - 8);
            else if (pack == "materialf" || pack == "phosphorf" || pack == "fluentuif" || pack == "tablerf" || pack == "mdi") return id;
            if (filled != null && Exists(filled)) return filled;
            // an outline device icon without a filled twin — the filled Material icon of what it shows
            DevKind shown;
            if (KindOfIcon(name, out shown)) return ForKind("materialf", shown);
            return id;
        }

        static bool KindOfIcon(string name, out DevKind kind)
        {
            kind = DevKind.Other;
            if (name.Contains("mouse")) kind = DevKind.Mouse;
            else if (name.Contains("keyboard")) kind = DevKind.Keyboard;
            else if (name.Contains("headphone") || name.Contains("headset") || name.Contains("earbud") || name.Contains("airpod")) kind = DevKind.Headset;
            else if (name.Contains("gamepad") || name.Contains("controller") || name.Contains("joystick") || name.Contains("esports")) kind = DevKind.Gamepad;
            else if (name.Contains("speaker")) kind = DevKind.Speaker;
            else return false;
            return true;
        }

        static readonly HashSet<string> missing = new HashSet<string>();

        public static bool Exists(string id)
        {
            lock (gate)
            {
                if (id == null || missing.Contains(id)) return false;
                if (Template(id) != null) return true;
                missing.Add(id);
                return false;
            }
        }

        // The device's own group goes first in the gallery.
        public static int GroupFor(DevKind kind)
        {
            string n = kind == DevKind.Mouse ? "mouse" : kind == DevKind.Keyboard ? "keyboard" : kind == DevKind.Headset ? "audio" :
                       kind == DevKind.Gamepad ? "gamepad" : kind == DevKind.Speaker ? "speaker" : "other";
            return Array.IndexOf(GroupNames, n);
        }

        // ------------------------------------------------------------------ vector icons
        // The icon data (assets/icons.dat, made by tools/gen_icons.py) is a deflate-compressed text resource:
        // "id<TAB>K path" per line, K = S stroked outline, F filled (non-zero), E filled (even-odd).
        // It is unpacked only while needed: the settings window holds it open for the gallery,
        // otherwise each icon is parsed once and the text is dropped again.

        class Ico
        {
            public GraphicsPath Path;
            public bool Fill;
        }

        static readonly object gate = new object();
        static Dictionary<string, string> data;
        static readonly Dictionary<string, Ico> cache = new Dictionary<string, Ico>();
        static int holders;

        static readonly string[] vectorPacks = { "lucide:", "tabler:", "tablerf:", "material:", "materialf:", "phosphor:", "phosphorf:", "fluentui:", "fluentuif:", "mdi:" };

        public static bool IsVector(string id)
        {
            if (id == null) return false;
            foreach (var p in vectorPacks) if (id.StartsWith(p, StringComparison.Ordinal)) return true;
            return false;
        }

        // The settings window keeps the icon text unpacked while it is open (the gallery shows hundreds of icons).
        public static void Hold() { lock (gate) holders++; }

        public static void Release()
        {
            lock (gate)
            {
                if (holders > 0) holders--;
                if (holders > 0) return;
                data = null;
                foreach (var v in cache.Values) v.Path.Dispose();
                cache.Clear();
            }
        }

        static Dictionary<string, string> Load()
        {
            var d = new Dictionary<string, string>(512);
            try
            {
                using (var s = typeof(IconLib).Assembly.GetManifestResourceStream("icons.dat"))
                using (var z = new DeflateStream(s, CompressionMode.Decompress))
                using (var r = new StreamReader(z, Encoding.UTF8))
                {
                    string line;
                    while ((line = r.ReadLine()) != null)
                    {
                        int t = line.IndexOf('\t');
                        if (t > 0) d[line.Substring(0, t)] = line.Substring(t + 1);
                    }
                }
            }
            catch (Exception ex) { Log.Write("Icons: " + ex.Message); }
            return d;
        }

        // call under gate
        static Ico Template(string id)
        {
            Ico ico;
            if (cache.TryGetValue(id, out ico)) return ico;
            // an id this build does not have (settings from a newer version): do not unpack the whole file again
            // on every draw, the charging animation draws 12 times a second
            if (missing.Contains(id)) return null;
            if (data == null) data = Load();
            string d;
            if (data.TryGetValue(id, out d) && d.Length > 2)
            {
                ico = new Ico { Fill = d[0] != 'S', Path = Parse(d.Substring(2)) };
                ico.Path.FillMode = d[0] == 'E' ? FillMode.Alternate : FillMode.Winding;
                cache[id] = ico;
            }
            else if (data.Count > 0) missing.Add(id);   // not when the resource could not be read
            if (holders == 0) data = null;    // nobody browses the gallery — do not keep the text in memory
            return ico;
        }

        static GraphicsPath Parse(string d)
        {
            var path = new GraphicsPath();
            var nums = new List<float>();
            char cmd = ' ';
            PointF cur = PointF.Empty, start = PointF.Empty;
            int i = 0;
            while (i <= d.Length)
            {
                char ch = i < d.Length ? d[i] : 'E';
                if (ch == 'M' || ch == 'L' || ch == 'C' || ch == 'Z' || ch == 'E')
                {
                    // run the pending command
                    if (cmd == 'M' && nums.Count >= 2)
                    {
                        path.StartFigure();
                        cur = start = new PointF(nums[0], nums[1]);
                    }
                    else if (cmd == 'L' && nums.Count >= 2)
                    {
                        var pt = new PointF(nums[0], nums[1]);
                        path.AddLine(cur, pt);
                        cur = pt;
                    }
                    else if (cmd == 'C' && nums.Count >= 6)
                    {
                        var pt = new PointF(nums[4], nums[5]);
                        path.AddBezier(cur, new PointF(nums[0], nums[1]), new PointF(nums[2], nums[3]), pt);
                        cur = pt;
                    }
                    else if (cmd == 'Z')
                    {
                        path.CloseFigure();
                        cur = start;
                    }
                    nums.Clear();
                    cmd = ch;
                    i++;
                    continue;
                }
                if (ch == ' ' || ch == ',') { i++; continue; }
                int j = i + 1;    // a number: optional minus, digits, dot ("-.5" and "1.5.5" never occur in generated data)
                while (j < d.Length && (char.IsDigit(d[j]) || d[j] == '.')) j++;
                float v;
                if (float.TryParse(d.Substring(i, j - i), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) nums.Add(v);
                i = j;
            }
            return path;
        }

        // Draws a vector icon centered in box. Outline icons: the stroke scales with size (2 of 24, as in the original).
        public static void Draw(Graphics g, string id, RectangleF box, Color c)
        {
            Draw(g, id, box, c, 1.15f);
        }

        // minStroke — the thinnest outline in pixels (tiny tray icons need a heavier line to stay visible)
        public static void Draw(Graphics g, string id, RectangleF box, Color c, float minStroke)
        {
            float side = Math.Min(box.Width, box.Height);
            if (side < 2 || id == null) return;
            GraphicsPath p;
            bool fill;
            lock (gate)
            {
                var t = Template(id);
                if (t == null) return;
                p = (GraphicsPath)t.Path.Clone();
                fill = t.Fill;
            }
            float k = side / 24f;
            using (p)
            using (var m = new Matrix())
            {
                m.Translate(box.X + box.Width / 2f, box.Y + box.Height / 2f);
                m.Scale(k, k);
                m.Translate(-12f, -12f);
                p.Transform(m);
                var old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (fill)
                    using (var b = new SolidBrush(c)) g.FillPath(b, p);
                else
                    using (var pen = new Pen(c, Math.Max(minStroke, 2f * k)))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        g.DrawPath(pen, p);
                    }
                g.SmoothingMode = old;
            }
        }

        // Filled charging bolt (24×24 grid, soft corners).
        static readonly PointF[] boltPts =
        {
            new PointF(13.6f, 2.2f), new PointF(4.6f, 13.4f), new PointF(11.2f, 13.4f),
            new PointF(10.2f, 21.8f), new PointF(19.4f, 10.4f), new PointF(12.8f, 10.4f)
        };

        public static void Bolt(Graphics g, RectangleF box, Color c)
        {
            Bolt(g, box, c, 0, Color.Empty);
        }

        // halo > 0 — first an outline in the background color of width halo (badge over another icon)
        public static void Bolt(Graphics g, RectangleF box, Color c, float halo, Color haloColor)
        {
            // the bolt is narrow (≈62% of its width), so the square can be larger than the box width
            float side = Math.Min(box.Height, box.Width * 1.55f);
            if (side < 2) return;
            float k = side / 24f;
            var pts = new PointF[boltPts.Length];
            float ox = box.X + (box.Width - side) / 2f, oy = box.Y + (box.Height - side) / 2f;
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(ox + boltPts[i].X * k, oy + boltPts[i].Y * k);
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (halo > 0)
                using (var hp = new Pen(haloColor, Math.Max(0.8f, 1.6f * k) + halo * 2))
                {
                    hp.LineJoin = LineJoin.Round;
                    g.DrawPolygon(hp, pts);
                    using (var hb = new SolidBrush(haloColor)) g.FillPolygon(hb, pts);
                }
            using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
            using (var pen = new Pen(c, Math.Max(0.8f, 1.6f * k)))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawPolygon(pen, pts);
            }
            g.SmoothingMode = old;
        }

        public static string Title(string id)
        {
            if (string.IsNullOrEmpty(id)) return L.T("tab.auto");
            int c = id.IndexOf(':');
            string n = c >= 0 ? id.Substring(c + 1) : id;
            return n.Replace("device-", "").Replace('-', ' ');
        }
    }
}
