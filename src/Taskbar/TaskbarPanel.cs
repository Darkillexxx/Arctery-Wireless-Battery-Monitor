using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Arctery
{
    class TaskbarPanel : NativeWindow
    {

        const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_LBUTTONDBLCLK = 0x203,
                  WM_RBUTTONUP = 0x205, WM_MOUSELEAVE = 0x2A3, WM_MOUSEACTIVATE = 0x21, WM_CAPTURECHANGED = 0x215;

        readonly TrayApp app;
        readonly TipForm tip = new TipForm();
        ContextMenuStrip menu;
        IntPtr taskbar;
        Native.RECT tbScreen;
        int tbW, tbH;
        int curX, curW;
        int lastDefRight;   // the notification area's edge the bar was placed against
        int lastTbW;        // and the taskbar width then (a new width means a new screen, not a tray change)
        List<DeviceState> devices = new List<DeviceState>();
        List<PanelCell> cells = new List<PanelCell>();
        bool visibleNow;
        int curH;
        int hover = -1;
        bool tracking, pressed, dragging, suppressUp;
        int pressScreenX, pressOffset;
        bool failedLogged;

        public TaskbarPanel(TrayApp app)
        {
            this.app = app;
        }

        public bool HasItems { get { return Handle != IntPtr.Zero && cells.Count > 0; } }

        static float scaleCache = -1;

        static float Scale
        {
            get
            {
                if (scaleCache < 0)
                    using (var g = Graphics.FromHwnd(IntPtr.Zero)) scaleCache = g.DpiX / 96f;
                return scaleCache;
            }
        }

        // Creates the window inside the taskbar (or re-creates it after Explorer restarts). false — failed.
        bool Ensure()
        {
            IntPtr tb = Native.FindWindow("Shell_TrayWnd", null);
            if (tb == IntPtr.Zero) return false;
            Native.RECT cr;
            if (!Native.GetClientRect(tb, out cr) || !Native.GetWindowRect(tb, out tbScreen)) return false;
            tbW = cr.Right - cr.Left;
            tbH = cr.Bottom - cr.Top;
            if (tbW <= 0 || tbH <= 0 || tbH > tbW) return false; // vertical taskbar — not supported

            if (Handle != IntPtr.Zero && tb == taskbar && Native.IsWindow(Handle)) return true;
            if (Handle != IntPtr.Zero)
            {
                try { DestroyHandle(); } catch { }
            }
            taskbar = tb;

            var cp = new CreateParams();
            cp.Caption = "ArcteryPanel";
            cp.ClassStyle = 0x8; // CS_DBLCLKS
            cp.Style = 0x40000000 | 0x04000000; // WS_CHILD | WS_CLIPSIBLINGS
            cp.ExStyle = 0x00080000 | 0x80 | 0x08000000; // WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
            cp.Parent = tb;
            cp.X = 0;
            cp.Y = 0;
            cp.Width = 1;
            cp.Height = tbH;
            visibleNow = false;
            try { CreateHandle(cp); }
            catch (Exception ex)
            {
                if (!failedLogged) { failedLogged = true; Log.Write("Panel: could not embed into the taskbar: " + ex.Message); }
                return false;
            }
            return Handle != IntPtr.Zero;
        }

        public void Hide()
        {
            cells.Clear();
            tip.Hide();
            if (Handle != IntPtr.Zero) Native.ShowWindow(Handle, 0);
            visibleNow = false;
        }

        public void Destroy()
        {
            tip.Hide();
            if (Handle != IntPtr.Zero)
            {
                try { DestroyHandle(); } catch { }
            }
        }

        // Called every couple of seconds: adapt to taskbar size changes and Explorer restarts.
        public void CheckPosition()
        {
            if (devices.Count == 0) return;
            IntPtr tb = Native.FindWindow("Shell_TrayWnd", null);
            Native.RECT r;
            bool changed = tb != taskbar || Handle == IntPtr.Zero || !Native.IsWindow(Handle) ||
                           !Native.GetWindowRect(tb, out r) || r.Left != tbScreen.Left || r.Top != tbScreen.Top ||
                           r.Right != tbScreen.Right || r.Bottom != tbScreen.Bottom;
            // the tray area grows or shrinks (a USB stick icon, the input language) while the taskbar stays the same:
            // follow it, or the bar covers tray icons or leaves a gap until the next battery change
            if (!changed && !dragging && DefaultRight() != lastDefRight) changed = true;
            if (changed) Redraw(devices);
            else if (!dragging) Native.SetWindowPos(Handle, Native.HWND_TOP, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        // Default spot: the right side of the taskbar — left of the notification area (clock, tray icons).
        int DefaultRight()
        {
            float s = Scale;
            IntPtr notify = Native.FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            Native.RECT nr;
            if (notify != IntPtr.Zero && Native.GetWindowRect(notify, out nr))
            {
                int left = nr.Left - tbScreen.Left;
                if (nr.Right - nr.Left > 0 && left > tbW / 2 && left < tbW) return left - (int)(6 * s);
            }
            return tbW - (int)(330 * s);
        }

        int ClampX(int x, int w)
        {
            return Math.Max(0, Math.Min(x, tbW - w));
        }

        float phase;

        public bool AnyCharging
        {
            get
            {
                foreach (var d in devices) if (d.Charging && d.Connected && d.Percent < 100) return true;
                return false;
            }
        }

        // Charging animation frame: redraw only the image, without re-creating the window.
        public void Animate(float ph)
        {
            phase = ph;
            if (Handle != IntPtr.Zero && devices.Count > 0 && !dragging) Redraw(devices);
        }

        public bool Redraw(List<DeviceState> list)
        {
            devices = list;
            if (list.Count == 0) { Hide(); return true; }
            if (!Ensure()) return false;

            List<PanelCell> newCells;
            using (var bmp = PanelRenderer.Draw(list, tbH, Scale, hover, Render.LightTaskbar(), Color.Empty, phase, out newCells))
            {
                cells = newCells;
                int width = bmp.Width;
                // Tray icons come and go (a click on a tray icon can add one for a few seconds). A bar docked at the
                // tray follows its edge, so it neither covers icons nor leaves a gap. A bar the owner dragged away
                // stays where it was put: its offset from the tray edge is adjusted by the same amount.
                int def = DefaultRight();
                int offset = TrayApp.Settings.PanelOffset;
                if (lastDefRight != 0 && def != lastDefRight && tbW == lastTbW && offset < -(int)(48 * Scale))
                {
                    offset += lastDefRight - def;
                    TrayApp.Settings.PanelOffset = offset;
                }
                lastDefRight = def;
                lastTbW = tbW;
                int x = ClampX(def + offset - width, width);
                if (x != curX || width != curW || tbH != curH || !visibleNow)
                {
                    curX = x;
                    curW = width;
                    curH = tbH;
                    visibleNow = true;
                    Native.SetWindowPos(Handle, Native.HWND_TOP, curX, 0, width, tbH, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                }
                Present(bmp);
            }
            return true;
        }

        public Rectangle ScreenBounds
        {
            get { return new Rectangle(tbScreen.Left + curX, tbScreen.Top, curW, tbH); }
        }

        // Output the image with per-pixel alpha (smooth text without halos on any taskbar).
        void Present(Bitmap bmp)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            IntPtr mem = Native.CreateCompatibleDC(screen);
            IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Native.SelectObject(mem, hbmp);
            try
            {
                var size = new Native.SIZE();
                size.CX = bmp.Width;
                size.CY = bmp.Height;
                var src = new Native.POINT();
                var blend = new Native.BLENDFUNCTION();
                blend.BlendOp = 0;          // AC_SRC_OVER
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1;      // AC_SRC_ALPHA
                if (!Native.UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, mem, ref src, 0, ref blend, 2 /* ULW_ALPHA */))
                {
                    if (!failedLogged) { failedLogged = true; Log.Write("Panel: UpdateLayeredWindow error " + Marshal.GetLastWin32Error()); }
                }
            }
            finally
            {
                Native.SelectObject(mem, old);
                Native.DeleteObject(hbmp);
                Native.DeleteDC(mem);
                Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }

        int CellAt(int x)
        {
            for (int i = 0; i < cells.Count; i++)
                if (x >= cells[i].X && x < cells[i].X + cells[i].W) return i;
            return -1;
        }

        void ShowTip()
        {
            if (hover < 0 || hover >= cells.Count || dragging) { tip.Hide(); return; }
            var c = cells[hover];
            // the taskbar's rectangle right now: an auto-hide taskbar may have slid in since the last check
            Native.RECT r;
            if (!Native.GetWindowRect(taskbar, out r)) r = tbScreen;
            tip.ShowAbove(c.Tip, r.Left + curX + c.X + c.W / 2, r.Top, r.Bottom);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_MOUSEACTIVATE:
                    m.Result = new IntPtr(3); // MA_NOACTIVATE
                    return;

                case WM_MOUSEMOVE:
                {
                    int x = (short)(m.LParam.ToInt64() & 0xFFFF);
                    if (!tracking)
                    {
                        var tme = new Native.TRACKMOUSEEVENT();
                        tme.cbSize = Marshal.SizeOf(typeof(Native.TRACKMOUSEEVENT));
                        tme.dwFlags = 2; // TME_LEAVE
                        tme.hwndTrack = Handle;
                        tracking = Native.TrackMouseEvent(ref tme);
                    }
                    // the button was released somewhere we did not hear about: no drag without a held button
                    if (pressed && (m.WParam.ToInt64() & 1) == 0) pressed = false;   // MK_LBUTTON
                    if (pressed)
                    {
                        int dx = Cursor.Position.X - pressScreenX;
                        if (!dragging && Math.Abs(dx) > 4 * Scale)
                        {
                            dragging = true;
                            tip.Hide();
                        }
                        if (dragging)
                        {
                            TrayApp.Settings.PanelOffset = pressOffset + dx;
                            curX = ClampX(DefaultRight() + TrayApp.Settings.PanelOffset - curW, curW);
                            Native.SetWindowPos(Handle, Native.HWND_TOP, curX, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                            return;
                        }
                    }
                    int hv = CellAt(x);
                    if (hv != hover)
                    {
                        hover = hv;
                        Redraw(devices);
                        ShowTip(); // move the tooltip only when moving to another device
                    }
                    break;
                }

                case WM_MOUSELEAVE:
                    tracking = false;
                    if (hover != -1 && !pressed)
                    {
                        hover = -1;
                        Redraw(devices);
                    }
                    tip.Hide();
                    break;

                case WM_LBUTTONDOWN:
                    pressed = true;
                    dragging = false;
                    pressScreenX = Cursor.Position.X;
                    pressOffset = TrayApp.Settings.PanelOffset;
                    Native.SetCapture(Handle);
                    return;

                case WM_LBUTTONUP:
                    if (suppressUp)
                    {
                        // the release after a double click — do not count it as a separate click
                        suppressUp = false;
                        pressed = false;
                        dragging = false;
                        Native.ReleaseCapture();
                        return;
                    }
                    bool wasDragging = dragging;
                    pressed = false;
                    dragging = false;
                    Native.ReleaseCapture();
                    if (wasDragging)
                    {
                        // keep the bar within the taskbar and remember the spot
                        int clampedOffset = curX + curW - DefaultRight();
                        TrayApp.Settings.PanelOffset = clampedOffset;
                        TrayApp.Settings.Save();
                    }
                    else
                    {
                        tip.Hide();
                        app.PanelClicked();
                    }
                    return;

                case WM_CAPTURECHANGED:
                    // capture taken away during a press (Alt+Tab, Win+L, a UAC prompt): the press is over,
                    // otherwise the next mouse move over the bar would start dragging with no button held
                    pressed = false;
                    if (dragging)
                    {
                        dragging = false;
                        TrayApp.Settings.PanelOffset = curX + curW - DefaultRight();
                        TrayApp.Settings.Save();
                    }
                    break;

                case WM_LBUTTONDBLCLK:
                {
                    int x = (short)(m.LParam.ToInt64() & 0xFFFF);
                    int i = CellAt(x);
                    tip.Hide();
                    suppressUp = true;
                    app.PanelDoubleClicked(i >= 0 ? cells[i].Key : null);
                    return;
                }

                case WM_RBUTTONUP:
                {
                    int x = (short)(m.LParam.ToInt64() & 0xFFFF);
                    int i = CellAt(x);
                    tip.Hide();
                    if (menu != null) menu.Dispose();
                    menu = app.CreateMenu(i >= 0 ? cells[i].Key : null);
                    menu.Show(Cursor.Position, ToolStripDropDownDirection.AboveRight);
                    Native.SetForegroundWindow(menu.Handle);
                    return;
                }
            }
            base.WndProc(ref m);
        }
    }
}
