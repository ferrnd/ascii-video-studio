// The XP window frame (blue Luna title bar with its own buttons), toolbar icons,
// the style picker and the terminal-style video preview.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AsciiVideoStudio
{
    // A form with the Luna frame drawn by the app. On Linux the window manager's frame is kept.
    class XpForm : Form
    {
        protected readonly XpTitleBar TitleBar;
        readonly bool custom = Media.IsWindows;
        const int Border = 4;

        public XpForm()
        {
            if (!custom) return;
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(Border, 0, Border, Border);
            BackColor = Xp.Frame;
            DoubleBuffered = true;
            TitleBar = new XpTitleBar(this);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                if (custom) cp.Style |= 0x00020000 | 0x00080000 | 0x00010000;   // minimize box, system menu, maximize box: taskbar clicks work
                return cp;
            }
        }

        public void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Maximized) { WindowState = FormWindowState.Normal; return; }
            var area = Screen.FromHandle(Handle).WorkingArea;
            var bounds = Screen.FromHandle(Handle).Bounds;
            MaximizedBounds = new Rectangle(area.X - bounds.X, area.Y - bounds.Y, area.Width, area.Height);
            WindowState = FormWindowState.Maximized;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (!custom) return;
            if (WindowState == FormWindowState.Maximized) { Padding = Padding.Empty; Region = null; }
            else
            {
                Padding = new Padding(Border, 0, Border, Border);
                var path = new GraphicsPath();
                int r = 14;
                path.AddArc(0, 0, r, r, 180, 90);
                path.AddArc(Width - r, 0, r, r, 270, 90);
                path.AddLine(Width, r / 2, Width, Height);
                path.AddLine(Width, Height, 0, Height);
                path.CloseFigure();
                var old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
            Invalidate();
        }

        protected override void OnActivated(EventArgs e) { base.OnActivated(e); SetActive(true); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); SetActive(false); }

        void SetActive(bool active)
        {
            if (!custom) return;
            BackColor = active ? Xp.Frame : Xp.FrameInactive;
            TitleBar.Active = active;
            TitleBar.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!custom) return;
            using (var p = new Pen(TitleBar.Active ? Xp.Hex(0x0019CF) : Xp.Hex(0x5A7EDC)))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84;
            if (custom && m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                var p = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
                int g = 6;
                bool l = p.X < g, r = p.X >= Width - g, t = p.Y < g, b = p.Y >= Height - g;
                int hit = t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 : l ? 10 : r ? 11 : t ? 12 : b ? 15 : 0;
                if (hit != 0) { m.Result = (IntPtr)hit; return; }
            }
            base.WndProc(ref m);
        }
    }

    sealed class XpTitleBar : Control
    {
        readonly XpForm form;
        public bool Active = true;
        int hot = -1, down = -1;     // 0 minimize, 1 maximize, 2 close
        static readonly Bitmap AppIcon = Icons.App();

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        public XpTitleBar(XpForm form)
        {
            this.form = form;
            Dock = DockStyle.Top;
            Height = 30;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            form.TextChanged += (s, e) => Invalidate();
        }

        Rectangle ButtonRect(int i) { return new Rectangle(Width - 5 - (3 - i) * 23 + 2, 5, 21, 21); }

        int HitButton(Point p) { for (int i = 0; i < 3; i++) if (ButtonRect(i).Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitButton(e.Location);
            if (h != hot) { hot = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            down = HitButton(e.Location);
            if (down >= 0) { Invalidate(); return; }
            if (e.Clicks == 2) { form.ToggleMaximize(); return; }
            ReleaseCapture();
            SendMessage(form.Handle, 0xA1, (IntPtr)2, IntPtr.Zero);   // WM_NCLBUTTONDOWN on the caption: Windows moves the window
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int was = down;
            down = -1;
            Invalidate();
            if (was < 0 || HitButton(e.Location) != was) return;
            if (was == 0) form.WindowState = FormWindowState.Minimized;
            else if (was == 1) form.ToggleMaximize();
            else form.Close();
        }

        protected override void WndProc(ref Message m)
        {
            // let the form resize from the top edge
            if (m.Msg == 0x84 && form.WindowState == FormWindowState.Normal)
            {
                var p = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
                if (p.Y < 4 || p.X < 4 || p.X >= Width - 4) { m.Result = (IntPtr)(-1); return; }
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var r = ClientRectangle;
            if (Active)
                Xp.Vertical(g, r, new[] { Xp.Hex(0x3D95FF), Xp.Hex(0x0A62F0), Xp.Hex(0x0055EA), Xp.Hex(0x0058EE), Xp.Hex(0x0047D0) }, new[] { 0f, .1f, .45f, .88f, 1f });
            else
                Xp.Vertical(g, r, new[] { Xp.Hex(0xB4CBF6), Xp.Hex(0x8FADEC), Xp.Hex(0x7A9AE6), Xp.Hex(0x7E9EE9), Xp.Hex(0x6E8EDD) }, new[] { 0f, .1f, .45f, .88f, 1f });

            g.DrawImage(AppIcon, 7, (Height - 16) / 2, 16, 16);
            var textRect = new Rectangle(28, 0, Width - 28 - 80, Height);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            if (Active) TextRenderer.DrawText(g, form.Text, Xp.Title, new Rectangle(textRect.X + 1, textRect.Y + 1, textRect.Width, textRect.Height), Xp.Hex(0x0A1883), flags);
            TextRenderer.DrawText(g, form.Text, Xp.Title, textRect, Active ? Color.White : Xp.Hex(0xD8E4F8), flags);

            for (int i = 0; i < 3; i++) DrawButton(g, i);
        }

        void DrawButton(Graphics g, int i)
        {
            var r = ButtonRect(i);
            bool close = i == 2;
            Color top, bottom;
            if (close) { top = Xp.Hex(0xE5795E); bottom = Xp.Hex(0xC23A1A); }
            else { top = Xp.Hex(0x5592F8); bottom = Xp.Hex(0x1A55D8); }
            if (!Active) { top = Xp.Hex(0x9FB6EE); bottom = Xp.Hex(0x7E99E3); }
            if (down == i && hot == i) { var t = top; top = bottom; bottom = t; }
            else if (hot == i) { top = ControlPaint.Light(top, .25f); bottom = ControlPaint.Light(bottom, .25f); }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Xp.Round(r, 3))
            {
                using (var b = new LinearGradientBrush(r, top, bottom, 45f)) g.FillPath(b, path);
                using (var p = new Pen(Color.White)) g.DrawPath(p, path);
            }
            g.SmoothingMode = SmoothingMode.None;
            using (var p = new Pen(Color.White, 2f))
            {
                int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
                if (i == 0) g.FillRectangle(Brushes.White, r.X + 5, r.Bottom - 7, 7, 3);
                else if (i == 1)
                {
                    if (form.WindowState == FormWindowState.Maximized)
                    {
                        g.DrawRectangle(Pens.White, r.X + 8, r.Y + 4, 8, 7); g.FillRectangle(Brushes.White, r.X + 8, r.Y + 4, 8, 2);
                        g.FillRectangle(new SolidBrush(bottom), r.X + 5, r.Y + 8, 8, 8);
                        g.DrawRectangle(Pens.White, r.X + 5, r.Y + 8, 8, 7); g.FillRectangle(Brushes.White, r.X + 5, r.Y + 8, 8, 2);
                    }
                    else { g.DrawRectangle(Pens.White, r.X + 5, r.Y + 5, 10, 10); g.FillRectangle(Brushes.White, r.X + 5, r.Y + 5, 10, 3); }
                }
                else
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawLine(p, cx - 4, cy - 4, cx + 4, cy + 4);
                    g.DrawLine(p, cx + 4, cy - 4, cx - 4, cy + 4);
                    g.SmoothingMode = SmoothingMode.None;
                }
            }
        }
    }

    // Small icons drawn at startup, so the exe carries no image files.
    static class Icons
    {
        static Bitmap New(int size, Action<Graphics> draw)
        {
            var b = new Bitmap(size, size);
            using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; draw(g); }
            return b;
        }

        public static Bitmap App()
        {
            return New(16, g =>
            {
                g.SmoothingMode = SmoothingMode.None;
                g.FillRectangle(Brushes.Black, 0, 1, 16, 14);
                g.DrawRectangle(Pens.White, 0, 1, 15, 13);
                using (var p = new Pen(Xp.Hex(0x33FF33), 1.6f)) { g.DrawLine(p, 3, 5, 6, 8); g.DrawLine(p, 6, 8, 3, 11); g.DrawLine(p, 8, 11, 12, 11); }
            });
        }

        public static Bitmap Folder()
        {
            return New(20, g =>
            {
                using (var b = new SolidBrush(Xp.Hex(0xE8B423))) g.FillRectangle(b, 2, 4, 7, 4);
                using (var b = new LinearGradientBrush(new Rectangle(2, 6, 16, 11), Xp.Hex(0xFFE38A), Xp.Hex(0xE8B423), 90f)) g.FillRectangle(b, 2, 6, 16, 11);
                using (var p = new Pen(Xp.Hex(0xB07D10))) { g.DrawRectangle(p, 2, 6, 16, 11); g.DrawLine(p, 2, 4, 8, 4); }
            });
        }

        public static Bitmap Play(bool playing)
        {
            return New(20, g =>
            {
                using (var b = new LinearGradientBrush(new Rectangle(2, 2, 16, 16), Xp.Hex(0x6BD35A), Xp.Hex(0x1F8A12), 90f))
                {
                    if (playing) { g.FillRectangle(b, 4, 3, 4, 14); g.FillRectangle(b, 11, 3, 4, 14); }
                    else g.FillPolygon(b, new[] { new Point(5, 3), new Point(16, 10), new Point(5, 17) });
                }
                using (var p = new Pen(Xp.Hex(0x16650C)))
                {
                    if (playing) { g.DrawRectangle(p, 4, 3, 4, 14); g.DrawRectangle(p, 11, 3, 4, 14); }
                    else g.DrawPolygon(p, new[] { new Point(5, 3), new Point(16, 10), new Point(5, 17) });
                }
            });
        }

        public static Bitmap Reset()
        {
            return New(20, g =>
            {
                using (var p = new Pen(Xp.Hex(0x215DC6), 2.6f)) g.DrawArc(p, 4, 4, 12, 12, 200, 270);
                using (var b = new SolidBrush(Xp.Hex(0x215DC6))) g.FillPolygon(b, new[] { new Point(1, 7), new Point(8, 6), new Point(4, 12) });
            });
        }

        public static Bitmap Film()
        {
            return New(20, g =>
            {
                g.SmoothingMode = SmoothingMode.None;
                using (var b = new SolidBrush(Xp.Hex(0x3A3A3A))) g.FillRectangle(b, 2, 3, 16, 14);
                using (var b = new SolidBrush(Xp.Hex(0x7FB8FF))) g.FillRectangle(b, 5, 6, 10, 8);
                for (int y = 4; y < 16; y += 3) { g.FillRectangle(Brushes.White, 3, y, 1, 2); g.FillRectangle(Brushes.White, 16, y, 1, 2); }
            });
        }
    }

    // Style picker drawn like an Explorer icon view: thumbnails with names, blue selection.
    sealed class StyleList : XpControl
    {
        static readonly string[] Names = { "Vivid", "Original", "Matrix", "B&W", "Custom" };
        static readonly Color[] Ink = { Xp.Hex(0xFF7A1A), Xp.Hex(0xB08A62), Xp.Hex(0x00FF00), Xp.Hex(0xDDDDDD), Color.Empty };
        int selected;
        public Color CustomInk = Xp.Hex(0x00FFD0);
        public event EventHandler SelectedChanged;

        public StyleList() { Height = 50; BackColor = Color.White; }

        public int Selected
        {
            get { return selected; }
            set { if (value == selected) return; selected = value; Invalidate(); var h = SelectedChanged; if (h != null) h(this, EventArgs.Empty); }
        }

        Rectangle Cell(int i) { int w = (Width - 4) / Names.Length; return new Rectangle(2 + i * w, 3, w, Height - 6); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            for (int i = 0; i < Names.Length; i++) if (Cell(i).Contains(e.Location)) Selected = i;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.White);
            using (var p = new Pen(Xp.FieldEdge)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            for (int i = 0; i < Names.Length; i++)
            {
                var c = Cell(i);
                var th = new Rectangle(c.X + (c.Width - 30) / 2, c.Y + 2, 30, 22);
                g.FillRectangle(Brushes.Black, th);
                Xp.Text(g, "@#", Xp.Mono, i == 4 ? CustomInk : Ink[i], th, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                bool on = i == selected;
                using (var p = new Pen(on ? Xp.Select : Color.Gray, on ? 2 : 1)) g.DrawRectangle(p, th);
                Size ts = TextRenderer.MeasureText(Names[i], Xp.Small);
                var label = new Rectangle(c.X + (c.Width - ts.Width) / 2 - 1, th.Bottom + 3, ts.Width + 2, ts.Height);
                if (on) using (var b = new SolidBrush(Xp.Select)) g.FillRectangle(b, label);
                Xp.Text(g, Names[i], Xp.Small, on ? Color.White : Color.Black, label, TextFormatFlags.HorizontalCenter);
            }
        }
    }

    // Black terminal that shows the ASCII video, a command line on top and a status line below.
    sealed class TerminalView : Control
    {
        public Player Player;
        public string Command = "ascii";
        public string StatusLeft = "", StatusRight = "";
        bool cursor = true;
        readonly Timer blink = new Timer { Interval = 530 };
        static readonly Color Green = Xp.Hex(0x33FF33), DimGreen = Xp.Hex(0x1C9C1C), Line = Xp.Hex(0x0A3A0A);
        public const int Bar = 17;

        public TerminalView()
        {
            BackColor = Color.Black;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            blink.Tick += (s, e) => { cursor = !cursor; Invalidate(new Rectangle(0, 0, Width, Bar)); };
            blink.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.Black);
            // sunken border
            ControlPaint.DrawBorder3D(g, ClientRectangle, Border3DStyle.SunkenOuter);
            var inner = Rectangle.Inflate(ClientRectangle, -2, -2);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

            var top = new Rectangle(inner.X + 5, inner.Y, inner.Width - 10, Bar);
            Xp.Text(g, "C:\\> " + Command + (cursor ? "_" : " "), Xp.Mono, Green, top, flags);
            var bottom = new Rectangle(inner.X + 5, inner.Bottom - Bar, inner.Width - 10, Bar);
            Xp.Text(g, StatusLeft, Xp.Mono, DimGreen, bottom, flags);
            Xp.Text(g, StatusRight, Xp.Mono, DimGreen, bottom, flags | TextFormatFlags.Right);
            using (var p = new Pen(Line))
            {
                g.DrawLine(p, inner.X, inner.Y + Bar, inner.Right - 1, inner.Y + Bar);
                g.DrawLine(p, inner.X, inner.Bottom - Bar - 1, inner.Right - 1, inner.Bottom - Bar - 1);
            }

            var screen = new Rectangle(inner.X + 4, inner.Y + Bar + 4, inner.Width - 8, inner.Height - 2 * Bar - 9);
            var pl = Player;
            if (pl == null)
            {
                Xp.Text(g, "No video loaded.\n\nDrop a video here, or use File > Open video.", Xp.Mono, Green, screen,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }
            lock (pl.Gate)
            {
                var img = pl.Image;
                if (img == null || screen.Width <= 0 || screen.Height <= 0) return;
                float scale = Math.Min((float)screen.Width / img.Width, (float)screen.Height / img.Height);
                int w = (int)(img.Width * scale), h = (int)(img.Height * scale);
                g.InterpolationMode = scale < 1 ? InterpolationMode.Bilinear : InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(img, screen.X + (screen.Width - w) / 2, screen.Y + (screen.Height - h) / 2, w, h);
            }
        }

        protected override void Dispose(bool disposing) { if (disposing) blink.Dispose(); base.Dispose(disposing); }
    }
}
