// Own notification card (bottom-right, above the taskbar). Does not depend on Windows notification
// settings or Focus Assist, matches the app style, fades in and out, stacks.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Arctery
{
    class Toast : Form
    {
        static readonly List<Toast> open = new List<Toast>();

        readonly string title, text, icon;
        readonly Color tint;
        readonly Timer timer;
        readonly DateTime born = DateTime.Now;
        DateTime hideAt;
        bool closing, hover;
        readonly int titleW, titleExtra;   // the title's width beside the small "Arctery", and the height of its second line
        float baseY, targetY, curY;
        const int FadeMs = 180, OutMs = 240;
        readonly int LifeMs = (TrayApp.Settings != null ? TrayApp.Settings.ToastSeconds : 7) * 1000;

        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        // Tick count of the user's last keyboard or mouse input.
        static uint LastInput()
        {
            var li = new LASTINPUTINFO();
            li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            return GetLastInputInfo(ref li) ? li.dwTime : (uint)Environment.TickCount;
        }
        readonly uint bornInput = (uint)Environment.TickCount;

        static int State()
        {
            try { int st; if (SHQueryUserNotificationState(out st) == 0) return st; }
            catch { }
            return 0;
        }

        // The PC is locked, the screen saver runs or another user is signed in: nobody can see a card.
        public static bool Locked() { return State() == 1; }

        // A full-screen game or app (2, 3), a presentation (4), a Windows Store app in full screen (7).
        public static bool FullScreen() { int st = State(); return st == 2 || st == 3 || st == 4 || st == 7; }

        public static bool UserBusy() { int st = State(); return st == 1 || st == 2 || st == 3 || st == 4 || st == 7; }

        // what a click on the card does besides closing it (opening the update, for example)
        public Action Clicked;

        public static Toast Show(string title, string text, string icon, Color tint, bool sound)
        {
            var t = new Toast(title, text, icon, tint);
            open.Add(t);
            t.Restack(true);
            t.Show();
            if (sound) try { SystemSounds.Exclamation.Play(); } catch { }
            return t;
        }

        // for UI snapshots: the card drawn into a picture, never shown
        public static Bitmap Preview(string title, string text, string icon, Color tint)
        {
            using (var t = new Toast(title, text, icon, tint))
            {
                t.timer.Stop();
                t.Location = new Point(-32000, -32000);
                t.CreateControl();
                var bmp = new Bitmap(t.Width, t.Height);
                t.DrawToBitmap(bmp, new Rectangle(0, 0, t.Width, t.Height));
                return bmp;
            }
        }

        Toast(string title, string text, string icon, Color tint)
        {
            this.title = title;
            this.text = text;
            this.icon = icon;
            this.tint = tint;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Card;
            AutoScaleMode = AutoScaleMode.None;
            Opacity = 0;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

            int w = Theme.P(360);
            int textW = w - TextLeft - Theme.P(18);
            int th = TextRenderer.MeasureText(text ?? "", Theme.UiFont(9.5f, false), new Size(textW, int.MaxValue),
                                              TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl).Height;
            // The title gives way only to the small "Arctery" label, and a title that still does not fit (the
            // version in "Arctery 4.3.10 is available" in some languages) takes a second line, not an ellipsis.
            titleW = textW - TextRenderer.MeasureText("Arctery", Theme.UiFont(8f, false), Size.Empty, TitleFlags).Width - Theme.P(10);
            int line = TextRenderer.MeasureText("Ag", TitleFont, Size.Empty, TitleFlags).Height;
            int tw = TextRenderer.MeasureText(title ?? "", TitleFont, new Size(titleW, int.MaxValue), TitleFlags | TextFormatFlags.WordBreak).Height;
            titleExtra = tw > line ? line : 0;
            int h = Math.Max(Theme.P(76), Theme.P(16) + Theme.P(22) + titleExtra + Theme.P(4) + Math.Min(th, Theme.P(60)) + Theme.P(16));
            Size = new Size(w, h);
            hideAt = born.AddMilliseconds(LifeMs);

            timer = new Timer();
            timer.Interval = 15;
            timer.Tick += (s, e) => Step();
            timer.Start();
        }

        int TextLeft { get { return Theme.P(68); } }
        static Font TitleFont { get { return Theme.UiFont(10.5f, true); } }
        const TextFormatFlags TitleFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08 | 0x80 | 0x08000000; // TOPMOST | TOOLWINDOW | NOACTIVATE
                cp.ClassStyle |= 0x20000;               // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindow(Handle, Theme.Card, true);
        }

        void Restack(bool initial)
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            float y = wa.Bottom - Theme.P(14);
            for (int i = open.Count - 1; i >= 0; i--)
            {
                var t = open[i];
                y -= t.Height;
                t.targetY = y;
                if (initial && t == this) { t.baseY = y + Theme.P(14); t.curY = t.baseY; t.Location = new Point(wa.Right - Width - Theme.P(14), (int)t.curY); }
                y -= Theme.P(10);
            }
        }

        void Step()
        {
            var now = DateTime.Now;
            if (hover && !closing) hideAt = now.AddMilliseconds(2500);
            // How long the card stays (Settings → Notifications): a number — that many seconds; "back" (default) — if
            // there was no keyboard or mouse input since it appeared (the user is away, the monitor may be off), it
            // waits and the 7 seconds start when they are back; "close" — until it is clicked.
            string stay = TrayApp.Settings != null ? TrayApp.Settings.ToastStay : "back";
            bool away = !closing && (now - born).TotalMilliseconds > FadeMs &&
                        (stay == "close" || (stay == "back" && unchecked((int)(LastInput() - bornInput)) <= 0));
            if (away) hideAt = now.AddMilliseconds(LifeMs);
            bool moving = Math.Abs(curY - targetY) > 0.5f;
            timer.Interval = away && !moving ? 250 : 15; // a card that just waits costs almost nothing
            if (!closing && now >= hideAt) closing = true;

            double op;
            if (closing)
            {
                double k = (now - hideAt).TotalMilliseconds / OutMs;
                op = Math.Max(0, 1 - k);
                if (k >= 1) { Finish(); return; }
            }
            else op = Math.Min(1, (now - born).TotalMilliseconds / FadeMs);
            if (Math.Abs(Opacity - op) > 0.01) Opacity = op;
            if (!closing) Invalidate(); // remaining-time strip

            // slide smoothly to our place in the stack
            if (Math.Abs(curY - targetY) > 0.5f)
            {
                curY += (targetY - curY) * 0.25f;
                Location = new Point(Left, (int)Math.Round(curY));
            }
        }

        void Finish()
        {
            timer.Stop();
            open.Remove(this);
            Close();
            foreach (var t in open) t.Restack(false);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!closing) { closing = true; hideAt = DateTime.Now; }
            var c = Clicked;
            Clicked = null;
            if (c != null) try { c(); } catch (Exception ex) { Log.Write("Toast click: " + ex.Message); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(hover ? Theme.CardHover : Theme.Card);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            // icon in a colored circle
            float d = Theme.P(40);
            var c = new RectangleF(Theme.P(16), (Height - d) / 2f, d, d);
            using (var b = new SolidBrush(Color.FromArgb(46, tint))) g.FillEllipse(b, c);
            IconLib.Draw(g, icon, RectangleF.Inflate(c, -Theme.P(8), -Theme.P(8)), tint);

            int x = TextLeft, top = Theme.P(16);
            int w = Width - x - Theme.P(18);
            Theme.DrawText(g, "Arctery", Theme.UiFont(8f, false), Theme.Text3, new Rectangle(x, top - Theme.P(2), w, Theme.P(16)),
                           TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
            Theme.DrawText(g, title, TitleFont, Theme.Text, new Rectangle(x, top, titleW, Theme.P(22) + titleExtra),
                           TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis);
            int by = top + Theme.P(26) + titleExtra;
            Theme.DrawText(g, text ?? "", Theme.UiFont(9.5f, false), Theme.Text2, new Rectangle(x, by, w, Height - by - Theme.P(10)),
                           TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis);

            // remaining-time strip
            if (!closing)
            {
                double left = Math.Max(0, (hideAt - DateTime.Now).TotalMilliseconds / LifeMs);
                using (var b = new SolidBrush(Color.FromArgb(120, tint)))
                    g.FillRectangle(b, 0, Height - Theme.P(2), (float)(Width * Math.Min(1, left)), Theme.P(2));
            }
            using (var p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }
}
