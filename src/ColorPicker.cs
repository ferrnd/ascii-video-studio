// A small color picker that applies the color while you drag, with no OK button.
// It closes when you click elsewhere or press Esc / Enter.

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AsciiVideoStudio
{
    sealed class ColorPicker : Form
    {
        const int Pad = 8, BoxW = 220, BoxH = 150, HueH = 16, Swatch = 20;
        static readonly Color[] Presets = {
            Color.FromArgb(255, 26, 26), Color.FromArgb(255, 140, 0), Color.FromArgb(255, 221, 0), Color.FromArgb(40, 220, 60),
            Color.FromArgb(0, 220, 220), Color.FromArgb(30, 110, 255), Color.FromArgb(42, 0, 80), Color.FromArgb(150, 40, 255),
            Color.FromArgb(255, 40, 200), Color.White, Color.Black,
        };

        public event Action<Color> ColorChanged;

        float hue, sat, val;            // 0..360, 0..1, 0..1
        readonly Bitmap box = new Bitmap(BoxW, BoxH, PixelFormat.Format32bppRgb);
        readonly Bitmap hueBar = new Bitmap(BoxW, HueH, PixelFormat.Format32bppRgb);
        Rectangle boxRect, hueRect, swatchRect;
        int dragging;                   // 0 none, 1 box, 2 hue bar

        public ColorPicker(Color start)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            BackColor = Xp.Face;
            DoubleBuffered = true;

            boxRect = new Rectangle(Pad, Pad, BoxW, BoxH);
            hueRect = new Rectangle(Pad, boxRect.Bottom + Pad, BoxW, HueH);
            swatchRect = new Rectangle(Pad, hueRect.Bottom + Pad, BoxW, Swatch);
            ClientSize = new Size(BoxW + 2 * Pad, swatchRect.Bottom + Pad);

            FromColor(start);
            for (int x = 0; x < BoxW; x++)
            {
                Color c = FromHsv(360f * x / BoxW, 1, 1);
                for (int y = 0; y < HueH; y++) hueBar.SetPixel(x, y, c);
            }
            DrawBox();

            Deactivate += (s, e) => Close();
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) Close(); };
        }

        // opens the picker just below `anchor`, kept on screen
        public void ShowBelow(Control anchor, IWin32Window owner)
        {
            var p = anchor.PointToScreen(new Point(0, anchor.Height + 2));
            var screen = Screen.FromControl(anchor).WorkingArea;
            p.X = Math.Max(screen.Left, Math.Min(p.X, screen.Right - Width));
            if (p.Y + Height > screen.Bottom) p.Y = anchor.PointToScreen(Point.Empty).Y - Height - 2;
            Location = p;
            Show(owner);
        }

        void FromColor(Color c)
        {
            int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
            val = max / 255f;
            sat = max == 0 ? 0 : (max - min) / (float)max;
            if (max != min) hue = c.GetHue();
        }

        static Color FromHsv(float h, float s, float v)
        {
            float c = v * s, x = c * (1 - Math.Abs(h / 60f % 2 - 1)), m = v - c;
            float r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return Color.FromArgb((int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }

        // saturation left to right, brightness bottom to top, for the current hue
        void DrawBox()
        {
            Color pure = FromHsv(hue % 360, 1, 1);
            var data = box.LockBits(new Rectangle(0, 0, BoxW, BoxH), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            var row = new int[BoxW];
            for (int y = 0; y < BoxH; y++)
            {
                float v = 1 - (float)y / (BoxH - 1);
                for (int x = 0; x < BoxW; x++)
                {
                    float s = (float)x / (BoxW - 1);
                    int r = (int)((255 + (pure.R - 255) * s) * v), g = (int)((255 + (pure.G - 255) * s) * v), b = (int)((255 + (pure.B - 255) * s) * v);
                    row[x] = (r << 16) | (g << 8) | b;
                }
                Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), BoxW);
            }
            box.UnlockBits(data);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.DrawImageUnscaled(box, boxRect.Location);
            g.DrawImageUnscaled(hueBar, hueRect.Location);

            // markers
            int mx = boxRect.Left + (int)(sat * (BoxW - 1)), my = boxRect.Top + (int)((1 - val) * (BoxH - 1));
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.DrawEllipse(Pens.Black, mx - 6, my - 6, 12, 12);
            g.DrawEllipse(Pens.White, mx - 5, my - 5, 10, 10);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            int hx = hueRect.Left + (int)(hue / 360f * (BoxW - 1));
            g.DrawRectangle(Pens.Black, hx - 2, hueRect.Top - 2, 4, HueH + 3);
            g.DrawRectangle(Pens.White, hx - 1, hueRect.Top - 1, 2, HueH + 1);

            for (int i = 0; i < Presets.Length; i++)
            {
                var r = SwatchAt(i);
                using (var brush = new SolidBrush(Presets[i])) g.FillRectangle(brush, r);
                g.DrawRectangle(Pens.Gray, r);
            }
            using (var p = new Pen(Xp.Hex(0x0831D9))) g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        Rectangle SwatchAt(int i)
        {
            int step = BoxW / Presets.Length;
            return new Rectangle(swatchRect.Left + i * step, swatchRect.Top, step - 3, Swatch - 1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (boxRect.Contains(e.Location)) dragging = 1;
            else if (hueRect.Contains(e.Location)) dragging = 2;
            else
            {
                for (int i = 0; i < Presets.Length; i++)
                    if (SwatchAt(i).Contains(e.Location)) { FromColor(Presets[i]); DrawBox(); Changed(); }
                return;
            }
            Track(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e) { if (dragging != 0) Track(e.Location); }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = 0; }

        void Track(Point p)
        {
            if (dragging == 1)
            {
                sat = Math.Max(0, Math.Min(1, (p.X - boxRect.Left) / (float)(BoxW - 1)));
                val = Math.Max(0, Math.Min(1, 1 - (p.Y - boxRect.Top) / (float)(BoxH - 1)));
            }
            else
            {
                hue = Math.Max(0, Math.Min(359.9f, (p.X - hueRect.Left) / (float)(BoxW - 1) * 360));
                DrawBox();
            }
            Changed();
        }

        void Changed()
        {
            Invalidate();
            var h = ColorChanged;
            if (h != null) h(FromHsv(hue % 360, sat, val));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { box.Dispose(); hueBar.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
