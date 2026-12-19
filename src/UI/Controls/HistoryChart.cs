using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace Arctery
{
    // Battery usage in the style of the iPhone battery screen, with a "24 hours / 7 days" switch in the header.
    //   24 hours: the battery level over the last 24 hours in 15-minute bars — grey on battery, green while
    //             charging (with a green band and a bolt above), red when low; gaps while the device was off.
    //   7 days:   battery used per day, the selected day highlighted with its value and date
    //             (hour by hour is what the 24-hour view is for).
    //   Footer:   used % and charging time for the last 24 hours / the selected day.
    class HistoryChart : DarkControl
    {
        public string Key;

        const int Days = 7;
        int selDay = Days - 1;      // 0 — the oldest, Days-1 — today
        int hoverDay = -1, hoverSlot = -1, hoverTab = -1;
        const int Slots = 24, SlotSec = 3600;   // 24 hours in hourly bars, like iOS
        HourBar[] slots;
        long slotsFrom;
        int slotsUsed;
        long slotsCharge;

        static bool Week { get { return TrayApp.Settings.ChartRange == "7d"; } }

        // both views have the same compact height
        int WantedHeight { get { return Theme.P(330); } }
        int TotalsTop { get { return Theme.P(262); } }
        string lastKey;

        static readonly Color Grey = Color.FromArgb(0x58, 0x58, 0x5E);
        static readonly Color Green = Color.FromArgb(0x30, 0xD1, 0x58);

        struct HourBar { public bool Has; public int P; public bool C; }

        class DayInfo
        {
            public DateTime Date;        // local midnight
            public long From, To;        // unix
            public int Used;             // used during the day, %
            public long ChargeSec;       // how long it was charging
            public bool Has;             // there was data
            public HourBar[] Hours = new HourBar[24];
        }

        DayInfo[] days;

        public HistoryChart()
        {
            Height = WantedHeight;
            Cursor = Cursors.Default;
        }

        static DateTime Epoch { get { return History.Epoch; } }
        static long Unix(DateTime local) { return (long)(local.ToUniversalTime() - Epoch).TotalSeconds; }
        static DateTime Local(long unix) { return Epoch.AddSeconds(unix).ToLocalTime(); }

        static CultureInfo Culture { get { return L.Culture; } }

        // ---------------------------------------------------------------- data

        void Build()
        {
            if (Key != lastKey) { lastKey = Key; selDay = Days - 1; }
            long nowT = History.Now();
            long end = (nowT / SlotSec + 1) * SlotSec;
            slotsFrom = end - Slots * SlotSec;
            slots = new HourBar[Slots];
            slotsUsed = 0;
            slotsCharge = 0;
            if (Key != null)
                slots = FillSlots(History.Range(Key, slotsFrom, end), slotsFrom, SlotSec, Slots, nowT, out slotsUsed, out slotsCharge);
            days = new DayInfo[Days];
            long now = History.Now();
            DateTime today = DateTime.Now.Date;
            for (int i = 0; i < Days; i++)
            {
                var d = new DayInfo();
                d.Date = today.AddDays(i - (Days - 1));
                d.From = Unix(d.Date);
                d.To = Unix(d.Date.AddDays(1));
                days[i] = d;
                if (Key == null) continue;
                var s = History.Range(Key, d.From, d.To);
                Fill(d, s, Math.Min(d.To, now));
            }
        }

        // Until when a device counts as charging based on this sample (without new data).
        static long ChargeUntil(HistSample x)
        {
            return x.P >= 100 ? long.MaxValue : x.T + History.ChargeHoldSec;
        }

        static void Fill(DayInfo d, List<HistSample> s, long end)
        {
            int used;
            long charge;
            d.Hours = FillSlots(s, d.From, 3600, 24, end, out used, out charge);
            d.Used = used;
            d.ChargeSec = charge;
            foreach (var h in d.Hours) if (h.Has) d.Has = true;
        }

        // Samples → n equal slots from 'from': the last level seen in each slot (a mouse that dozes off between
        // uses still gets its bar), whether it was charging (for at least 40 % of the slot, at most 6 minutes),
        // the % used while on battery (also across such naps) and the charging time.
        static HourBar[] FillSlots(List<HistSample> s, long from, long slot, int n, long end, out int used, out long chargeSec)
        {
            var bars = new HourBar[n];
            used = 0;
            chargeSec = 0;
            long minCharge = Math.Min(360, slot * 2 / 5);
            int si = 0;
            bool have = false, havePrev = false;
            HistSample cur = new HistSample(), prev = new HistSample();
            for (int h = 0; h < n; h++)
            {
                long h0 = from + h * slot, h1 = h0 + slot;
                if (h0 >= end) break;
                long hEnd = Math.Min(h1, end);
                long charging = 0, t = h0;
                bool seen = have && cur.P != History.Offline;
                HistSample on = cur;
                while (si < s.Count && s[si].T < h1)
                {
                    var x = s[si++];
                    long st = Math.Max(h0, Math.Min(x.T, hEnd));
                    if (have && cur.C && cur.P != History.Offline) charging += Math.Max(0, Math.Min(st, ChargeUntil(cur)) - t);
                    t = Math.Max(t, st);
                    // usage: the level drops while not charging
                    if (havePrev && prev.P != History.Offline && x.P != History.Offline && !x.C && x.P < prev.P && x.T >= from) used += prev.P - x.P;
                    if (x.P != History.Offline) { prev = x; havePrev = true; on = x; seen = true; }
                    cur = x;
                    have = true;
                }
                if (have && cur.C && cur.P != History.Offline) charging += Math.Max(0, Math.Min(hEnd, ChargeUntil(cur)) - t);
                chargeSec += charging;
                if (!seen) continue;
                bars[h].Has = true;
                bars[h].P = Math.Max(0, Math.Min(100, on.P));
                bars[h].C = charging >= minCharge || (hEnd - h0 < minCharge && cur.C && ChargeUntil(cur) > hEnd);
            }
            return bars;
        }

        // ---------------------------------------------------------------- layout

        int Pad { get { return Theme.P(18); } }
        int AxisW { get { return Theme.P(42); } }

        RectangleF DaysPlot { get { return new RectangleF(Pad, Theme.P(120), Width - 2 * Pad - AxisW, Theme.P(100)); } }
        RectangleF LevelPlot { get { return new RectangleF(Pad, Theme.P(112), Width - 2 * Pad - AxisW, Theme.P(108)); } }

        // "24 hours | 7 days" switch in the header
        Rectangle Tab(int i)
        {
            var f = Theme.UiFont(8.5f, false);
            int w0 = Theme.Measure(L.T("chart.24h"), f).Width + Theme.P(20), w1 = Theme.Measure(L.T("chart.7d"), f).Width + Theme.P(20);
            int h = Theme.P(26), y = Theme.P(14), right = Width - Pad;
            return i == 1 ? new Rectangle(right - w1, y, w1, h) : new Rectangle(right - w1 - w0, y, w0, h);
        }

        int TabAt(Point pt)
        {
            for (int i = 0; i < 2; i++) if (Tab(i).Contains(pt)) return i;
            return -1;
        }

        RectangleF DayBar(int i)
        {
            var p = DaysPlot;
            float slot = p.Width / Days, bw = Math.Min(slot * 0.5f, Theme.P(34));
            return new RectangleF(p.X + slot * i + (slot - bw) / 2f, p.Y, bw, p.Height);
        }

        int DayAt(Point pt)
        {
            var p = DaysPlot;
            if (!Week || pt.Y < p.Y - Theme.P(60) || pt.Y > p.Bottom + Theme.P(30) || pt.X < p.X || pt.X >= p.Right) return -1;
            return Math.Min(Days - 1, (int)((pt.X - p.X) / (p.Width / Days)));
        }

        int SlotAt(Point pt)
        {
            var p = LevelPlot;
            if (Week || pt.Y < p.Y - Theme.P(26) || pt.Y > p.Bottom + Theme.P(6) || pt.X < p.X || pt.X >= p.Right) return -1;
            return Math.Min(Slots - 1, (int)((pt.X - p.X) / (p.Width / Slots)));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int d = DayAt(e.Location), sl = SlotAt(e.Location), tb = TabAt(e.Location);
            if (d != hoverDay || sl != hoverSlot || tb != hoverTab)
            {
                hoverDay = d; hoverSlot = sl; hoverTab = tb;
                Invalidate();
            }
            Cursor = d >= 0 || tb >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hoverDay = hoverSlot = hoverTab = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int tb = TabAt(e.Location);
            if (tb >= 0 && (tb == 1) != Week)
            {
                TrayApp.Settings.ChartRange = tb == 1 ? "7d" : "24h";
                if (!TrayApp.TestMode) TrayApp.Settings.Save();
                hoverDay = hoverSlot = -1;
                Height = WantedHeight;    // the settings page lays itself out again
                if (Parent != null) Parent.PerformLayout();
                Invalidate();
            }
            int d = DayAt(e.Location);
            if (d >= 0 && d != selDay) { selDay = d; Invalidate(); }
            base.OnMouseClick(e);
        }

        // ---------------------------------------------------------------- painting

        static string HourLabel(int h, CultureInfo ci)
        {
            return h.ToString("00"); // like iOS: 00 06 12 18
        }

        // One letter per weekday, like iOS (the full short name for Arabic and Hebrew).
        static string DayLetter(DateTime d, CultureInfo ci)
        {
            string n = ci.DateTimeFormat.GetShortestDayName(d.DayOfWeek);
            if (L.Current == "ar" || L.Current == "he" || string.IsNullOrEmpty(n)) return n;
            return StringInfo.GetNextTextElement(n, 0).ToUpper(ci);
        }

        // "Nov 25" in English, "25 нояб." in Russian: the language's own month and day order, no year.
        static string MonthDay(DateTime t, CultureInfo ci)
        {
            string p = ci.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM");
            return t.ToString(p, ci);
        }

        // "11/19" or "19.11": the short date pattern of the language with the year left out.
        static string NumericMonthDay(CultureInfo ci)
        {
            string p = System.Text.RegularExpressions.Regex.Replace(ci.DateTimeFormat.ShortDatePattern, @"[^dM]*y+[^dM]*", "").Trim();
            return p.Length > 0 ? p : "d/M";
        }

        static string Clock(DateTime t, CultureInfo ci)
        {
            // 12-hour cultures keep their own order ("tt h:mm" in Korean), only without a leading zero
            string p = ci.DateTimeFormat.ShortTimePattern;
            return p.Contains("t") ? t.ToString(p.Replace("hh", "h"), ci) : t.ToString("HH:mm", ci);
        }

        void Grid(Graphics g, RectangleF p)
        {
            using (var pen = new Pen(Color.FromArgb(60, Theme.Text3), 1f))
                for (int lv = 0; lv <= 100; lv += 50)
                {
                    float y = (float)Math.Round(p.Bottom - p.Height * lv / 100f) + 0.5f;
                    g.DrawLine(pen, p.X, y, p.Right, y);
                    Theme.DrawText(g, lv + "%", Theme.UiFont(8f, false), Theme.Text3,
                                   new Rectangle((int)p.Right + Theme.P(8), (int)y - Theme.P(8), AxisW, Theme.P(16)), TextFormatFlags.Default);
                }
        }

        // a bar: rounded top corners, flat on the 0% line
        static GraphicsPath TopRounded(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            rad = Math.Min(rad, Math.Min(r.Width / 2f, r.Height));
            if (rad < 0.5f) { p.AddRectangle(r); return p; }
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddLine(r.Right, r.Y + rad, r.Right, r.Bottom);
            p.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            p.CloseFigure();
            return p;
        }

        static GraphicsPath Rounded(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2f);
            if (rad < 0.5f) { p.AddRectangle(r); return p; }
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.P(16), Theme.Card, Theme.Border);
            Build();
            var ci = Culture;
            var acc = Theme.Accent;
            int pad = Pad;
            var day = days[selDay];

            // title, "last charged" under it, the range switch on the right
            Theme.DrawText(g, L.T("chart.usage"), Theme.UiFont(10.5f, true), Theme.Text, new Rectangle(pad, Theme.P(14), Width - 2 * pad, Theme.P(22)), TextFormatFlags.Default);
            int lp; long at;
            if (Key != null && History.LastCharged(Key, out lp, out at))
            {
                var t = Local(at);
                string when = (DateTime.Now - t).TotalHours < 24 ? Clock(t, ci) : MonthDay(t, ci) + L.Comma + Clock(t, ci);
                Theme.DrawText(g, L.F("chart.lastcharged", lp, when), Theme.UiFont(9f, false), Theme.Text2,
                               new Rectangle(pad, Theme.P(37), Tab(0).X - pad - Theme.P(8), Theme.P(18)), TextFormatFlags.EndEllipsis);
            }
            PaintTabs(g);
            if (!Week) { Paint24h(g, ci); return; }

            // ---- per day
            var dp = DaysPlot;
            Grid(g, dp);
            for (int i = 0; i < Days; i++)
            {
                var d = days[i];
                var bar = DayBar(i);
                bool sel = i == selDay;
                if (d.Has)
                {
                    float hgt = Math.Max(Theme.P(3), dp.Height * Math.Min(100, d.Used) / 100f);
                    var r = new RectangleF(bar.X, dp.Bottom - hgt, bar.Width, hgt);
                    Color c = sel ? acc : (i == hoverDay ? Theme.Mix(Grey, Color.White, 0.15f) : Grey);
                    using (var path = Rounded(r, Theme.P(5)))
                    using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2),
                                                            Theme.Mix(c, Color.White, sel ? 0.12f : 0.06f), Theme.Mix(c, Color.Black, 0.12f), LinearGradientMode.Vertical))
                        g.FillPath(lg, path);
                }
                // weekday label (the first one also gets the date)
                string wd = DayLetter(d.Date, ci);
                var lr = new Rectangle((int)(bar.X + bar.Width / 2) - Theme.P(30), (int)dp.Bottom + Theme.P(8), Theme.P(60), Theme.P(16));
                Theme.DrawText(g, wd, Theme.UiFont(9f, sel), sel ? acc : Theme.Text2, lr, TextFormatFlags.HorizontalCenter);
                if (i == 0)
                    Theme.DrawText(g, d.Date.ToString(NumericMonthDay(ci), ci), Theme.UiFont(8f, false), Theme.Text3,
                                   new Rectangle(lr.X, lr.Bottom + Theme.P(1), lr.Width, Theme.P(14)), TextFormatFlags.HorizontalCenter);
            }

            // value of the selected day above its bar, with a thin line — like iOS
            {
                var bar = DayBar(selDay);
                float cx = bar.X + bar.Width / 2f;
                // a day without data says so in grey, in place of a number that would mean nothing
                string big = day.Has ? day.Used + "%" : L.T("chart.nodata");
                string date = MonthDay(day.Date, ci);
                var fBig = day.Has ? Theme.DisplayFont(20f, true) : Theme.UiFont(12f, true);
                var fDate = Theme.UiFont(9.5f, false);
                int wBig = Theme.Measure(big, fBig).Width, wDate = Theme.Measure(date, fDate).Width;
                int boxW = Math.Max(wBig, wDate) + Theme.P(4);
                bool right = cx > dp.X + dp.Width / 2f;
                int bx = right ? (int)cx - Theme.P(6) - boxW : (int)cx + Theme.P(6);
                int top = Theme.P(62);
                var fl = right ? TextFormatFlags.Right : TextFormatFlags.Default;
                Theme.DrawText(g, big, fBig, day.Has ? acc : Theme.Text3, new Rectangle(bx, top, boxW, Theme.P(34)),
                               fl | (day.Has ? TextFormatFlags.Default : TextFormatFlags.Bottom | TextFormatFlags.SingleLine));
                Theme.DrawText(g, date, fDate, Theme.Text2, new Rectangle(bx, top + Theme.P(34), boxW, Theme.P(18)), fl);
                float barTop = day.Has ? dp.Bottom - Math.Max(Theme.P(3), dp.Height * Math.Min(100, day.Used) / 100f) : dp.Bottom;
                using (var pen = new Pen(Color.FromArgb(200, acc), 1f))
                    g.DrawLine(pen, cx, top + Theme.P(4), cx, barTop - Theme.P(3));
            }

            // ---- day totals
            PaintTotals(g, day.Has, day.Used, day.ChargeSec);
        }

        void PaintTabs(Graphics g)
        {
            var all = Rectangle.Union(Tab(0), Tab(1));
            FillRound(g, new RectangleF(all.X + 0.5f, all.Y + 0.5f, all.Width - 1, all.Height - 1), Theme.P(8), Theme.Field, Theme.Border);
            var f = Theme.UiFont(8.5f, false);
            for (int i = 0; i < 2; i++)
            {
                var r = Tab(i);
                bool on = (i == 1) == Week;
                if (on)
                    FillRound(g, new RectangleF(r.X + 2.5f, r.Y + 2.5f, r.Width - 5, r.Height - 5), Theme.P(6), Theme.CardHover, Theme.BorderHi);
                Theme.DrawText(g, L.T(i == 0 ? "chart.24h" : "chart.7d"), f, on ? Theme.Text : (i == hoverTab ? Theme.Text : Theme.Text2), r,
                               TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        void PaintTotals(Graphics g, bool has, int used, long chargeSec)
        {
            int pad = Pad, top = TotalsTop;
            using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, pad, top, Width - pad, top);
            if (!has)
            {
                // no data for the period: one grey line instead of titles over a dash or a zero
                Theme.DrawText(g, L.T("chart.nodata"), Theme.UiFont(10f, false), Theme.Text3,
                               new Rectangle(pad, top + Theme.P(10), Width - 2 * pad, Theme.P(44)),
                               TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                return;
            }
            int colW = (Width - 2 * pad) / 2;
            Theme.DrawText(g, L.T("chart.used"), Theme.UiFont(9f, false), Theme.Text2, new Rectangle(pad, top + Theme.P(10), colW, Theme.P(18)), TextFormatFlags.Default);
            Theme.DrawText(g, used + "%", Theme.DisplayFont(15f, true), Theme.Text, new Rectangle(pad, top + Theme.P(28), colW, Theme.P(26)), TextFormatFlags.Default);
            Theme.DrawText(g, L.T("chart.chargetime"), Theme.UiFont(9f, false), Theme.Text2, new Rectangle(pad + colW, top + Theme.P(10), colW, Theme.P(18)), TextFormatFlags.Default);
            string ct = (chargeSec >= 60 ? History.Format(chargeSec / 3600.0) : L.F("t.min", 0)).Replace("≈ ", "");
            Theme.DrawText(g, ct, Theme.DisplayFont(15f, true), Theme.Text, new Rectangle(pad + colW, top + Theme.P(28), colW, Theme.P(26)), TextFormatFlags.Default);
        }

        // ---- the last 24 hours: battery level in hourly bars
        void Paint24h(Graphics g, CultureInfo ci)
        {
            int pad = Pad;
            var lp = LevelPlot;
            Grid(g, lp);
            float slot = lp.Width / Slots, gap = Math.Max(Theme.P(2), slot * 0.2f), bw = slot - gap;
            bool any = false;
            foreach (var b in slots) if (b.Has) { any = true; break; }

            // the hovered bar: time and level above the plot
            if (hoverSlot >= 0)
            {
                var t0 = Local(slotsFrom + (long)hoverSlot * SlotSec);
                var hb = slots[hoverSlot];
                string info = Clock(t0, ci) + L.Comma +
                              (hb.Has ? hb.P + "%" + (hb.C ? L.Comma + L.T("st.charging") : "") : L.T("chart.offline"));
                Theme.DrawText(g, info, Theme.UiFont(9f, false), Theme.Text, new Rectangle(pad, Theme.P(62), Width - 2 * pad, Theme.P(18)),
                               TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
            }

            if (!any)
                Theme.DrawText(g, L.T("chart.empty"), Theme.UiFont(9.5f, false), Theme.Text3, Rectangle.Round(lp), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            else
            {
                // The iOS look: grey bars on battery, red at the low level, green while charging. A charging
                // stretch gets a soft green backdrop and a green strip above the chart with a bolt on it.
                int k = 0;
                while (k < Slots)
                {
                    if (!slots[k].Has || !slots[k].C) { k++; continue; }
                    int a = k;
                    while (k < Slots && slots[k].Has && slots[k].C) k++;
                    bool dim = hoverSlot >= 0 && (hoverSlot < a || hoverSlot >= k);
                    float x0 = lp.X + a * slot, x1 = lp.X + k * slot - gap;
                    float stripY = lp.Y - Theme.P(12), stripH = Theme.P(6);
                    using (var b = new SolidBrush(Color.FromArgb(dim ? 22 : 38, Green)))
                        g.FillRectangle(b, x0, stripY, x1 - x0, lp.Bottom - stripY);
                    using (var path = Rounded(new RectangleF(x0, stripY, x1 - x0, stripH), stripH / 2f))
                    using (var b = new SolidBrush(dim ? Theme.Mix(Green, Theme.Card, 0.4f) : Green))
                        g.FillPath(b, path);
                    float bs = Theme.P(18);
                    IconLib.Bolt(g, new RectangleF((x0 + x1) / 2f - bs / 2f, stripY + stripH / 2f - bs / 2f, bs, bs),
                                 dim ? Theme.Mix(Green, Theme.Card, 0.4f) : Green, Theme.P(3), Theme.Card);
                }
                int low = TrayApp.Settings.LowThreshold;
                for (int i = 0; i < Slots; i++)
                {
                    var hb = slots[i];
                    if (!hb.Has) continue;
                    float hgt = Math.Max(Theme.P(2), lp.Height * hb.P / 100f);
                    var r = new RectangleF(lp.X + i * slot, lp.Bottom - hgt, bw, hgt);
                    Color c = hb.C ? Green : hb.P <= low ? Color.FromArgb(0xFF, 0x45, 0x3A) : Grey;
                    if (hoverSlot >= 0 && hoverSlot != i) c = Theme.Mix(c, Theme.Card, 0.4f);
                    using (var path = TopRounded(r, Theme.P(3)))
                    using (var b = new SolidBrush(c)) g.FillPath(b, path);
                }
            }
            // hour labels where the clock shows 00, 06, 12, 18
            for (int i = 0; i < Slots; i++)
            {
                var t = Local(slotsFrom + (long)i * SlotSec);
                if (t.Minute != 0 || t.Hour % 6 != 0) continue;
                float x = lp.X + i * slot;
                using (var pen = new Pen(Color.FromArgb(40, Theme.Text3))) g.DrawLine(pen, x, lp.Y, x, lp.Bottom);
                Theme.DrawText(g, HourLabel(t.Hour, ci), Theme.UiFont(8.5f, false), Theme.Text3,
                               new Rectangle((int)x, (int)lp.Bottom + Theme.P(7), Theme.P(60), Theme.P(16)), TextFormatFlags.Default);
            }
            PaintTotals(g, any, slotsUsed, slotsCharge);
        }
    }
}
