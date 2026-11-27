using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Arctery
{
    class DarkTextBox : DarkControl
    {
        public readonly TextBox Box;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        public DarkTextBox(string placeholder)
        {
            Height = Theme.P(38);
            Box = new TextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Theme.Field;
            Box.ForeColor = Theme.Text;
            Box.Font = Theme.UiFont(10.5f, false);
            Controls.Add(Box);
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
            if (placeholder != null)
                Box.HandleCreated += (s, e) => SendMessage(Box.Handle, 0x1501, new IntPtr(1), placeholder); // EM_SETCUEBANNER
            Cursor = Cursors.IBeam;
        }

        protected override void OnClick(EventArgs e) { if (Box != null) Box.Focus(); base.OnClick(e); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            // the base constructor changes the font and runs layout before the text box exists
            if (Box != null) Box.SetBounds(Theme.P(12), (Height - Box.Height) / 2, Width - Theme.P(24), Box.Height);
            base.OnLayout(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Prep(e);
            FillRound(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.P(8), Theme.Field,
                      Box != null && Box.Focused ? Theme.Accent : (hover ? Theme.BorderHi : Theme.Border));
        }
    }
}
