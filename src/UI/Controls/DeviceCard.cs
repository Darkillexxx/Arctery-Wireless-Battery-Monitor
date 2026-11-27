using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Arctery
{
    // ================================================================== device card

    class DeviceCard : DarkControl
    {
        public string Key;
        public DeviceState State;
        public bool Selected;
        public bool Interactive = true;
        public bool Compact;
        public event EventHandler Picked;

        public DeviceCard(string key, bool compact)
        {
            Key = key;
            Compact = compact;
            Height = Theme.P(compact ? 70 : 96);
        }

        protected override void OnClick(EventArgs e)
        {
            if (Interactive && Picked != null) Picked(this, EventArgs.Empty);
            base.OnClick(e);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            if (Interactive) Cursor = Cursors.Hand;
            base.OnMouseEnter(e);
        }

        public bool Animating
        {
            get { return State != null && State.Charging && State.Connected && State.Percent < 100 && TrayApp.Settings.PanelAnimate; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            if (Key == null) return;   // nothing selected yet
            var st = TrayApp.Settings;
            var ds = st.For(Key);
            var d = State;
            bool connected = d != null && d.Connected;
            int pct = d != null ? d.Percent : -1;
            var acc = Theme.Accent;

            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            FillRound(g, r, Theme.P(14),
                      Selected ? Theme.CardSel : (hover && Interactive ? Theme.CardHover : Theme.Card),
                      Selected ? acc : (hover && Interactive ? Theme.BorderHi : Theme.Border));
            if (Selected)
                using (var p = Theme.Round(RectangleF.Inflate(r, -0.5f, -0.5f), Theme.P(13)))
                using (var pen = new Pen(acc, 1.5f)) g.DrawPath(pen, p);

            // icon in a colored circle
            int pad = Theme.P(16);
            int cd = Theme.P(Compact ? 40 : 48);
            int cy = Compact ? (Height - cd) / 2 : Theme.P(16);
            Color ic = TrayApp.IconColorFor(ds, pct, connected, false);
            Color circle = string.IsNullOrEmpty(ds.IconColor) ? acc : ic;
            using (var b = new SolidBrush(Color.FromArgb(connected ? 40 : 18, circle))) g.FillEllipse(b, pad, cy, cd, cd);
            float isz = cd * 0.52f;
            string kindKind = ds.Kind ?? "Other";
            DevKind kind = d != null ? d.Kind : DevKind.Other;
            if (d == null) { try { kind = (DevKind)Enum.Parse(typeof(DevKind), kindKind); } catch { } }
            Render.DrawMark(g, TrayApp.IconFor(ds, kind), ds.CustomImage, ds.CustomText,
                            new RectangleF(pad + (cd - isz) / 2f, cy + (cd - isz) / 2f, isz, isz), ic);

            // text
            string name = !string.IsNullOrEmpty(ds.CustomName) ? ds.CustomName : (d != null ? d.Name : (ds.LastName ?? Key));
            string sub;
            if (!connected) sub = L.T("st.notconnected");
            else if (pct < 0) sub = L.T("st.nodata");
            else
            {
                string est = History.Estimate(d);
                sub = d.Charging ? L.T("st.charging") + (est != null ? L.Comma + L.F("st.tofull", est) : "") : (est != null ? L.F("st.left", est) : (d.Source ?? ""));
            }
            sub = L.Cap(sub);
            int tx = pad + cd + Theme.P(14);
            string val = !connected ? "" : pct < 0 ? "?" : pct + "%";   // "not connected" below says it, no dash needed
            var valFont = Compact ? Theme.DisplayFont(15f, true) : Theme.DisplayFont(20f, true);
            var vs = Theme.Measure(val, valFont);
            int valX = Width - pad - vs.Width;
            Color lvl = Render.LevelColor(connected ? pct : -1, st.LowThreshold, false);

            int nameY = Compact ? Theme.P(12) : Theme.P(17);
            bool bolt = connected && d.Charging;
            float bs = Theme.P(Compact ? 15 : 18);
            int nameRight = valX - Theme.P(10) - (connected ? (int)bs + Theme.P(2) : 0); // space for the bolt is permanent — the name does not shift
            var nameFont = Theme.UiFont(Compact ? 10f : 11f, true);
            if (string.IsNullOrEmpty(ds.CustomName)) name = FitName(name, nameFont, nameRight - tx);
            Theme.DrawText(g, name, nameFont, connected ? Theme.Text : Theme.Text2,
                           new Rectangle(tx, nameY, nameRight - tx, Theme.P(22)), TextFormatFlags.EndEllipsis);
            Theme.DrawText(g, sub, Theme.UiFont(Compact ? 8.5f : 9f, false), Theme.Text2,
                           new Rectangle(tx, nameY + Theme.P(Compact ? 20 : 23), valX - tx - Theme.P(10), Theme.P(18)), TextFormatFlags.EndEllipsis);
            Theme.DrawText(g, val, valFont, lvl, new Rectangle(valX, nameY - Theme.P(Compact ? 2 : 4), vs.Width + 2, vs.Height), TextFormatFlags.Default);
            if (bolt)
            {
                IconLib.Bolt(g, new RectangleF(valX - bs - Theme.P(3), nameY - Theme.P(Compact ? 2 : 4) + (vs.Height - bs) / 2f, bs, bs), Render.ChargeColor(false));
            }

            // charge bar
            float barH = Theme.P(Compact ? 4 : 6);
            float by = Compact ? Height - Theme.P(14) : Height - Theme.P(22);
            float bx = tx;
            float bw = Width - pad - bx;
            PanelRenderer.DrawBar(g, new RectangleF(bx, by, bw, barH), connected ? Math.Max(0, pct) : 0, false, lvl,
                                  Color.FromArgb(55, 255, 255, 255), Animating, TrayApp.AnimPhase, Theme.S);
        }

        // Long model names ("PRO X3 SUPERSTRIKE Wireless Mouse") do not fit a narrow card. When the whole
        // name does not fit, drop what the card already says: the brand in front and the generic words at
        // the end (the icon shows it is a mouse). The detail view still shows the full name.
        static readonly string[] Brands = { "Logitech G ", "Logitech ", "Razer ", "Sony ", "SteelSeries ", "Corsair ", "HyperX ", "ASUS ", "ROG " };
        static readonly HashSet<string> Generic = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wireless", "gaming", "mouse", "keyboard", "headset", "headphones", "earbuds", "controller",
            "gamepad", "mechanical", "bluetooth", "lightspeed", "hyperspeed", "edition", "-"
        };

        internal static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            string s = name.Trim();
            foreach (var b in Brands)
                if (s.Length > b.Length + 2 && s.StartsWith(b, StringComparison.OrdinalIgnoreCase)) { s = s.Substring(b.Length); break; }
            var words = new List<string>(s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            while (words.Count > 1 && Generic.Contains(words[words.Count - 1])) words.RemoveAt(words.Count - 1);
            string r = string.Join(" ", words.ToArray());
            return r.Length > 0 ? r : name;
        }

        static string FitName(string name, Font f, int width)
        {
            if (string.IsNullOrEmpty(name) || Theme.Measure(name, f).Width <= width) return name;
            return ShortName(name);
        }
    }
}
