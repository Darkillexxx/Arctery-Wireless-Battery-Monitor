using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Arctery
{
    // "Check for updates" at the bottom of the sidebar, on every page. It looks like the menu items above it
    // (same icon place, same text), so it reads as one more command:
    //   nothing new      → arrows, "Check for updates"; a click checks, the arrows turn, then "Up to date"
    //   a version is out → green arrow, green "Download latest version"; a click installs it and restarts
    class SideFooter : DarkControl
    {
        static readonly Color Green = Color.FromArgb(45, 190, 105);
        bool manual;            // the person clicked: the result is said for a few seconds
        string note;
        DateTime noteUntil;
        readonly Timer spin = new Timer();

        // The arrows turn by the clock, not by timer ticks, so the speed stays even. A check takes a fraction of a
        // second, which made the arrows twitch and snap back; now they speed up, turn for at least a second, then
        // slow down and come to rest upright (the icon looks the same every half turn), and only then the result shows.
        const double Speed = 0.36;      // degrees per millisecond, one turn a second
        const double EaseIn = 300;      // ms to reach full speed
        const double MinTurn = 1000;    // ms the arrows turn at least
        const double Brake = 120;       // degrees to slow down over
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        bool turning, stopping;
        double t0, ts, rest;            // start, when braking starts, the angle it stops at

        public SideFooter()
        {
            Height = Theme.P(40);
            Focusable(AccessibleRole.PushButton);
            BackColor = Theme.Side;
            Surface = Theme.Side;
            Cursor = Cursors.Hand;
            spin.Interval = 15;
            spin.Tick += (s, e) => Step();
            Announce();   // a name for Narrator before the updater reports anything
        }

        static bool Busy { get { return Updater.Checking || Updater.Installing; } }
        bool Settled { get { return !turning || Updater.Installing; } }
        bool Available { get { return Updater.Latest != null && !Updater.Installing && Settled; } }

        double Now { get { return clock.Elapsed.TotalMilliseconds; } }

        // the angle at a moment: speeding up, even turning, then braking to the resting angle
        double Angle(double now)
        {
            double t = now - t0;
            if (stopping && now >= ts)
            {
                double brakeTime = 2 * Brake / Speed;
                double u = Math.Min(1, (now - ts) / brakeTime);
                return rest - Brake * (1 - u) * (1 - u);
            }
            if (t < EaseIn) return Speed * t * t / (2 * EaseIn);
            return Speed * (t - EaseIn / 2);
        }

        void StartTurning()
        {
            if (turning) return;
            turning = true;
            stopping = false;
            t0 = Now;
            spin.Start();
        }

        void Step()
        {
            double now = Now;
            if (turning && !stopping && !Busy && now - t0 >= MinTurn)
            {
                // brake from the next point that leaves exactly Brake degrees to an upright rest
                double a = Angle(now);
                rest = Math.Ceiling((a + Brake) / 180) * 180;
                ts = (rest - Brake) / Speed + EaseIn / 2 + t0;
                stopping = true;
            }
            if (stopping && now >= ts + 2 * Brake / Speed)
            {
                turning = stopping = false;
                if (manual)
                {
                    manual = false;
                    if (Updater.Latest == null)
                    {
                        note = Updater.CheckError != null ? L.T("upd.nonet") : L.T("upd.uptodate");
                        noteUntil = DateTime.Now.AddSeconds(4);
                    }
                }
                Announce();
            }
            if (!turning && (note == null || DateTime.Now > noteUntil))
            {
                spin.Stop();
                if (note != null) { note = null; Announce(); }
            }
            Invalidate();
        }

        string Line()
        {
            if (Updater.Installing) return L.T("upd.installing");
            if (!Settled) return manual ? L.T("upd.checking") : L.T("upd.checkrow");
            if (Updater.Latest != null) return L.T("upd.download");
            if (note != null && DateTime.Now < noteUntil) return note;
            return L.T("upd.checkrow");
        }

        void Announce()
        {
            AccessibleName = Line();
            AccessibleDescription = Available ? L.F("upd.tip.update", Updater.Latest) : null;
        }

        // the updater changed something (called on the window's thread)
        public void Refresh2()
        {
            if (Busy) StartTurning();
            Announce();
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Updater.Installing) return;
            if (Available)
                Updater.Install(err => { var a = TrayApp.Instance; if (a != null) a.UpdateFailedFromAnyThread(); });
            else if (!Updater.Checking && !turning)
            {
                manual = true;
                note = null;
                StartTurning();
                Updater.CheckNow();
            }
            Refresh2();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) spin.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            bool avail = Available;
            // the same geometry as NavItem: highlight, icon at 24, text at 54
            var r = new RectangleF(Theme.P(10), 1, Width - Theme.P(20), Height - 2);
            if (avail) FillRound(g, r, Theme.P(8), Color.FromArgb(hover ? 52 : 34, Green), Color.Empty);
            else if (hover) FillRound(g, r, Theme.P(8), Theme.Card, Color.Empty);

            Color c = avail ? Green : hover ? Theme.Text : Theme.Text2;
            float s = Theme.P(18);
            var box = new RectangleF(Theme.P(24), (Height - s) / 2f, s, s);
            var st = g.Save();
            if (turning)
            {
                // the two arrows turn while it checks or installs
                float cx = box.X + s / 2f, cy = box.Y + s / 2f;
                g.TranslateTransform(cx, cy);
                g.RotateTransform((float)(Angle(Now) % 360));
                g.TranslateTransform(-cx, -cy);
            }
            IconLib.Draw(g, avail ? "lucide:download" : "lucide:refresh-cw", box, c);
            g.Restore(st);

            Theme.DrawText(g, Line(), Theme.UiFont(10f, avail), c, new Rectangle(Theme.P(54), 0, Width - Theme.P(60), Height),
                           TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}
