using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Arctery
{
    // Preview of the bar on a "taskbar".
    class PanelPreview : DarkControl
    {
        public bool Animating;   // something in the preview is charging — the settings window keeps it moving

        public PanelPreview()
        {
            Height = Theme.P(96);
        }

        static List<DeviceState> Sample()
        {
            var list = new List<DeviceState>();
            string[] names = { L.T("sample.mouse"), L.T("sample.keyboard"), L.T("sample.headset"), L.T("sample.pad") };
            DevKind[] kinds = { DevKind.Mouse, DevKind.Keyboard, DevKind.Headset, DevKind.Gamepad };
            int[] pcts = { 73, 44, 18, 65 };
            for (int i = 0; i < 4; i++)
            {
                var d = new DeviceState();
                d.Key = "sample:" + i;
                d.Name = names[i];
                d.Kind = kinds[i];
                d.Percent = pcts[i];
                d.Charging = i == 3;
                d.Source = "";
                list.Add(d);
            }
            return list;
        }

        // What the preview shows: exactly what the bar shows now — the user's devices with their real levels, icons,
        // colors and charging. When none is connected, the user's devices anyway, as "not connected" (that is the
        // truth). Only someone who never had a device sees a sample, labelled as an example.
        enum Mode { Live, AllOff, Sample }

        static List<DeviceState> Pick(TrayApp app, out Mode mode)
        {
            var live = app.ShownDevices(app.LastSnapshot);
            if (live.Count > 0) { mode = Mode.Live; return live; }
            var mine = app.LastSnapshot.Where(d => !TrayApp.Settings.Peek(d.Key).Hidden)
                          .OrderBy(d => TrayApp.KindOrder(d.Kind)).ThenBy(d => app.DisplayName(d)).ToList();
            if (mine.Count > 0) { mode = Mode.AllOff; return mine; }
            mode = Mode.Sample;
            return Sample();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            var app = TrayApp.Instance;
            Mode mode;
            var list = Pick(app, out mode);
            Animating = list.Any(d => d.Connected && d.Charging && d.Percent < 100);
            bool light = Render.LightTaskbar();
            var bar = new RectangleF(0.5f, Theme.P(14), Width - 1.5f, Theme.P(48));
            Color tb = light ? Color.FromArgb(238, 238, 240) : Color.FromArgb(30, 30, 33);
            FillRound(g, bar, Theme.P(10), tb, Theme.Border);
            List<PanelCell> cells;
            using (var bmp = PanelRenderer.Draw(list, (int)bar.Height, Theme.S, -1, light, tb, TrayApp.AnimPhase, out cells))
                g.DrawImageUnscaled(bmp, Math.Max(Theme.P(8), (int)(bar.X + (bar.Width - bmp.Width) / 2)), (int)bar.Y);
            string caption = mode == Mode.Live ? L.T("panel.preview") : mode == Mode.AllOff ? L.T("panel.preview.off") : L.T("panel.preview.sample");
            Theme.DrawText(g, caption, Theme.UiFont(8.5f, false), Theme.Text3,
                           new Rectangle(0, (int)bar.Bottom + Theme.P(8), Width, Theme.P(18)), TextFormatFlags.HorizontalCenter);
            Dim(g);
        }
    }
}
