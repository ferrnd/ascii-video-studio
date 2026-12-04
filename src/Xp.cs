// Windows XP (Luna) look, drawn by the app itself so it looks the same on every system:
// title bar, buttons, check boxes, radio buttons, sliders, combo boxes, group boxes and
// the status bar.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AsciiVideoStudio
{
    static class Xp
    {
        public static readonly Color Face = Color.FromArgb(24, 24, 24);
        public static readonly Color Edge = Color.FromArgb(58, 58, 58);
        public static readonly Color GroupEdge = Color.FromArgb(70, 70, 70);
        public static readonly Color Legend = Color.FromArgb(120, 170, 255);
        public static readonly Color FieldEdge = Color.FromArgb(90, 90, 90);
        public static readonly Color ControlEdge = Color.FromArgb(140, 140, 140);
        public static readonly Color Select = Color.FromArgb(49, 106, 197);
        public static readonly Color Check = Color.FromArgb(33, 161, 33);
        public static readonly Color Hot = Color.FromArgb(248, 179, 48);
        public static readonly Color Disabled = Color.FromArgb(100, 100, 100);
        public static readonly Color Fore = Color.FromArgb(232, 232, 232);
        public static readonly Color Field = Color.FromArgb(10, 10, 10);
        public static readonly Color Frame = Color.FromArgb(18, 18, 18);
        public static readonly Color FrameInactive = Color.FromArgb(60, 60, 60);

        public static readonly Font Ui = NewFont("Tahoma", 8.25f, FontStyle.Regular);
        public static readonly Font UiBold = NewFont("Tahoma", 8.25f, FontStyle.Bold);
        public static readonly Font Small = NewFont("Tahoma", 7.5f, FontStyle.Regular);
        public static readonly Font Title = NewFont("Trebuchet MS", 10f, FontStyle.Bold);
        public static readonly Font Mono = MonoFont(8.25f);

        static Font NewFont(string name, float size, FontStyle style)
        {
            var f = new Font(name, size, style);
            if (f.Name == name) return f;
            f.Dispose();
            return new Font(FontFamily.GenericSansSerif, size, style);
        }

        static Font MonoFont(float size)
        {
            foreach (var name in new[] { "Lucida Console", "Consolas" })
            {
                var f = new Font(name, size);
                if (f.Name == name) return f;
                f.Dispose();
            }
            return new Font(FontFamily.GenericMonospace, size);
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = radius * 2;
            if (radius <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Vertical(Graphics g, Rectangle r, Color[] colors, float[] stops)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), colors[0], colors[colors.Length - 1], 90f))
            {
                b.InterpolationColors = new ColorBlend { Colors = colors, Positions = stops };
                g.FillRectangle(b, r);
            }
        }

        public static void Text(Graphics g, string text, Font font, Color color, Rectangle r, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, text, font, r, color, flags | TextFormatFlags.NoPrefix);
        }

        public static Color Hex(int rgb) { return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
    }

    // Base for controls that track hover and press.
    abstract class XpControl : Control
    {
        protected bool hover, pressed;

        protected XpControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Xp.Face;
            Font = Xp.Ui;
            Cursor = Cursors.Default;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    }

    sealed class XpButton : XpControl
    {
        public bool IsDefault;
        public Color Swatch = Color.Empty;     // color buttons show a swatch and "..."
        public Image Icon;

        public XpButton(string text) { Text = text; Size = new Size(75, 23); }

        public static XpButton ForColor() { return new XpButton("...") { Size = new Size(48, 21) }; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Xp.Face);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Xp.Round(r, 3))
            {
                Color[] fill = pressed && hover
                    ? new[] { Xp.Hex(0x1E1E1E), Xp.Hex(0x2A2A2A), Xp.Hex(0x333333) }
                    : new[] { Xp.Hex(0x505050), Xp.Hex(0x303030), Xp.Hex(0x262626) };
                using (var b = new LinearGradientBrush(new Rectangle(0, -1, Width, Height + 2), fill[0], fill[2], 90f))
                {
                    b.InterpolationColors = new ColorBlend { Colors = fill, Positions = new[] { 0f, .86f, 1f } };
                    g.FillPath(b, path);
                }
                g.SmoothingMode = SmoothingMode.None;
                var inner = new Rectangle(1, 1, Width - 3, Height - 3);
                if (Enabled && hover && !pressed) Bevel(g, inner, Xp.Hex(0xFFF0CF), Xp.Hex(0xF9B33C), Xp.Hex(0xE59700));
                else if (Enabled && (IsDefault || Focused)) Bevel(g, inner, Xp.Hex(0x6FA0FF), Xp.Hex(0x4A7FE0), Xp.Hex(0x2F5FC0));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Enabled ? Xp.Hex(0x000000) : Xp.Hex(0x3A3A3A))) g.DrawPath(pen, path);
            }
            g.SmoothingMode = SmoothingMode.None;

            Color fore = Enabled ? Xp.Fore : Xp.Disabled;
            if (Swatch != Color.Empty)
            {
                var sw = new Rectangle(7, Height / 2 - 6, 20, 11);
                using (var b = new SolidBrush(Enabled ? Swatch : Xp.Face)) g.FillRectangle(b, sw);
                g.DrawRectangle(Enabled ? Pens.Gray : SystemPens.ControlDark, sw);
                Xp.Text(g, "...", Font, fore, new Rectangle(sw.Right, 0, Width - sw.Right - 3, Height - 1), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            var area = new Rectangle(0, 0, Width, Height - 1);
            if (Icon != null)
            {
                Size ts = TextRenderer.MeasureText(Text, Font);
                int x = (Width - Icon.Width - 4 - ts.Width) / 2;
                g.DrawImage(Icon, x, (Height - Icon.Height) / 2, Icon.Width, Icon.Height);
                area = new Rectangle(x + Icon.Width + 4, 0, ts.Width + 4, Height - 1);
                Xp.Text(g, Text, Font, fore, area, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                return;
            }
            Xp.Text(g, Text, Font, fore, area, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        static void Bevel(Graphics g, Rectangle r, Color top, Color middle, Color bottom)
        {
            using (var p = new Pen(top)) { g.DrawLine(p, r.Left + 1, r.Top, r.Right - 1, r.Top); }
            using (var p = new Pen(middle)) { g.DrawLine(p, r.Left, r.Top + 1, r.Left, r.Bottom - 1); g.DrawLine(p, r.Right, r.Top + 1, r.Right, r.Bottom - 1);
                                              g.DrawLine(p, r.Left + 1, r.Top + 1, r.Right - 1, r.Top + 1); }
            using (var p = new Pen(bottom)) { g.DrawLine(p, r.Left + 1, r.Bottom, r.Right - 1, r.Bottom); g.DrawLine(p, r.Left + 1, r.Bottom - 1, r.Right - 1, r.Bottom - 1); }
        }
    }

    // Check box, or radio button when Radio is set (radios in the same parent are exclusive).
    sealed class XpCheck : XpControl
    {
        public readonly bool Radio;
        bool isChecked;
        public event EventHandler CheckedChanged;

        public XpCheck(string text, bool radio = false)
        {
            Text = text; Radio = radio;
            Size = new Size(TextRenderer.MeasureText(text, Xp.Ui).Width + 22, 17);
        }

        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                if (value && Radio && Parent != null)
                    foreach (Control c in Parent.Controls)
                    {
                        var o = c as XpCheck;
                        if (o != null && o != this && o.Radio) o.Checked = false;
                    }
                Invalidate();
                var h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            if (Radio) Checked = true; else Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Xp.Face);
            int y = (Height - 13) / 2;
            var box = new Rectangle(0, y, 12, 12);
            Color[] fill = pressed ? new[] { Xp.Hex(0x111111), Xp.Hex(0x202020) } : new[] { Xp.Hex(0x1A1A1A), Xp.Hex(0x3A3A3A) };
            if (Radio)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new LinearGradientBrush(box, fill[0], fill[1], 45f)) g.FillEllipse(b, box);
                if (hover && Enabled) using (var p = new Pen(Xp.Hot, 2)) g.DrawEllipse(p, 2, y + 2, 8, 8);
                using (var p = new Pen(Enabled ? Xp.ControlEdge : Xp.Disabled)) g.DrawEllipse(p, box);
                if (isChecked)
                {
                    var dot = new Rectangle(3, y + 3, 6, 6);
                    using (var b = new LinearGradientBrush(dot, Xp.Hex(0x55D551), Xp.Hex(0x098E09), 45f)) g.FillEllipse(b, dot);
                }
                g.SmoothingMode = SmoothingMode.None;
            }
            else
            {
                using (var b = new LinearGradientBrush(box, fill[0], fill[1], 45f)) g.FillRectangle(b, box);
                if (hover && Enabled) using (var p = new Pen(Xp.Hot, 2)) g.DrawRectangle(p, 2, y + 2, 8, 8);
                using (var p = new Pen(Enabled ? Xp.ControlEdge : Xp.Disabled)) g.DrawRectangle(p, box);
                if (isChecked)
                    using (var p = new Pen(Enabled ? Xp.Check : Xp.Disabled, 2f))
                        g.DrawLines(p, new[] { new Point(3, y + 6), new Point(5, y + 8), new Point(9, y + 3) });
            }
            Xp.Text(g, Text, Font, Enabled ? Xp.Fore : Xp.Disabled, new Rectangle(17, 0, Width - 17, Height), TextFormatFlags.VerticalCenter);
        }
    }

    sealed class XpSlider : XpControl
    {
        int min, max = 100, value;
        public event EventHandler ValueChanged;
        public event EventHandler Released;     // the user let go of the thumb
        public bool Dragging { get { return pressed; } }

        public XpSlider(int minimum, int maximum, int initial)
        {
            min = minimum; max = Math.Max(minimum + 1, maximum); value = initial;
            Height = 22;
        }

        public int Maximum { get { return max; } set { max = Math.Max(min + 1, value); Value = this.value; Invalidate(); } }

        public int Value
        {
            get { return value; }
            set
            {
                int v = Math.Max(min, Math.Min(max, value));
                if (v == this.value) return;
                this.value = v;
                Invalidate();
                var h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        int ThumbX { get { return 5 + (int)((long)(value - min) * (Width - 11) / (max - min)); } }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (Enabled) Track(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (pressed) Track(e.X); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool was = pressed;
            base.OnMouseUp(e);
            var h = Released;
            if (was && h != null) h(this, EventArgs.Empty);
        }

        void Track(int x) { Value = min + (int)Math.Round((double)(x - 5) * (max - min) / Math.Max(1, Width - 11)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Xp.Face);
            int cy = Height / 2;
            var track = new Rectangle(2, cy - 2, Width - 5, 3);
            using (var b = new SolidBrush(Xp.Field)) g.FillRectangle(b, track);
            using (var p = new Pen(Xp.Hex(0x000000))) { g.DrawLine(p, track.Left, track.Top, track.Right, track.Top); g.DrawLine(p, track.Left, track.Top, track.Left, track.Bottom); }
            using (var p = new Pen(Xp.Hex(0x4A4A4A))) { g.DrawLine(p, track.Left, track.Bottom, track.Right, track.Bottom); g.DrawLine(p, track.Right, track.Top, track.Right, track.Bottom); }

            // pentagon thumb pointing down, like the XP trackbar
            int x = ThumbX, top = cy - 9;
            var pts = new[] { new Point(x - 5, top), new Point(x + 5, top), new Point(x + 5, top + 13), new Point(x, top + 18), new Point(x - 5, top + 13) };
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new LinearGradientBrush(new Rectangle(x - 5, top, 11, 19), Xp.Hex(0x6A6A6A), Xp.Hex(0x383838), 90f)) g.FillPolygon(b, pts);
            Color accent = !Enabled ? Xp.Disabled : (hover || pressed) ? Xp.Hex(0xFAC360) : Xp.Hex(0x21A121);
            using (var p = new Pen(accent, 2f)) { g.DrawLine(p, x - 4, top + 13, x, top + 17); g.DrawLine(p, x + 4, top + 13, x, top + 17); }
            using (var p = new Pen(Enabled ? Xp.Hex(0x0A0A0A) : Xp.Disabled)) g.DrawPolygon(p, pts);
            g.SmoothingMode = SmoothingMode.None;
        }
    }

    // Drop-down list drawn like the XP combo box; the list is a context menu.
    sealed class XpCombo : XpControl
    {
        public readonly List<object> Items = new List<object>();
        int selected = -1;
        public event EventHandler SelectedIndexChanged;

        public XpCombo(int width) { Size = new Size(width, 21); }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (value == selected) return;
                selected = value;
                Invalidate();
                var h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public object SelectedItem { get { return selected >= 0 && selected < Items.Count ? Items[selected] : null; } }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!Enabled || Items.Count == 0) return;
            var menu = new ContextMenuStrip { Renderer = XpRenderer.Instance, ShowImageMargin = false, Font = Xp.Ui };
            for (int i = 0; i < Items.Count; i++)
            {
                int index = i;
                var item = new ToolStripMenuItem(Items[i].ToString()) { AutoSize = false, Width = Width - 2, Height = 18, Checked = i == selected };
                item.Click += (s, a) => SelectedIndex = index;
                menu.Items.Add(item);
            }
            menu.Closed += (s, a) => BeginInvoke((Action)menu.Dispose);
            menu.Show(this, new Point(0, Height));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Xp.Field);
            g.DrawRectangle(new Pen(Enabled ? Xp.FieldEdge : Xp.Hex(0x3A3A3A)), 0, 0, Width - 1, Height - 1);
            var item = SelectedItem;
            if (item != null)
                Xp.Text(g, item.ToString(), Font, Enabled ? Xp.Fore : Xp.Disabled, new Rectangle(3, 0, Width - 22, Height), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            var b = new Rectangle(Width - 18, 2, 16, Height - 4);
            Color[] fill = !Enabled ? new[] { Xp.Hex(0x2A2A2A), Xp.Hex(0x222222) }
                         : pressed ? new[] { Xp.Hex(0x1E1E1E), Xp.Hex(0x3A3A3A) }
                         : hover ? new[] { Xp.Hex(0x6A6A6A), Xp.Hex(0x4A4A4A) }
                         : new[] { Xp.Hex(0x585858), Xp.Hex(0x383838) };
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Xp.Round(b, 2))
            {
                using (var br = new LinearGradientBrush(b, fill[0], fill[1], 90f)) g.FillPath(br, path);
                using (var p = new Pen(Enabled ? Xp.Hex(0x707070) : Xp.Hex(0x333333))) g.DrawPath(p, path);
            }
            g.SmoothingMode = SmoothingMode.None;
            int ax = b.Left + b.Width / 2, ay = b.Top + b.Height / 2 - 1;
            using (var p = new Pen(Enabled ? Xp.Fore : Xp.Disabled, 2f))
                g.DrawLines(p, new[] { new Point(ax - 3, ay - 1), new Point(ax, ay + 2), new Point(ax + 3, ay - 1) });
        }
    }

    // A text box with the XP field border.
    sealed class XpTextBox : Control
    {
        public readonly TextBox Box = new TextBox { BorderStyle = BorderStyle.None };

        public XpTextBox(Font font)
        {
            Box.Font = font;
            BackColor = Xp.Field;
            Box.BackColor = Xp.Field;
            Box.ForeColor = Xp.Fore;
            Height = Box.PreferredHeight + 6;
            Controls.Add(Box);
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            Box.SetBounds(4, (Height - Box.PreferredHeight) / 2, Width - 8, Box.PreferredHeight);
            base.OnLayout(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var p = new Pen(Xp.FieldEdge)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    // Group box with a rounded border and a blue caption. Children are stacked top to
    // bottom in the order they were added, and the group sizes itself to fit them.
    class XpGroup : Panel
    {
        readonly List<Control> stack = new List<Control>();
        public int Gap = 5;

        public XpGroup(string caption)
        {
            Text = caption;
            BackColor = Xp.Face;
            Font = Xp.Ui;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public T Add<T>(T c) where T : Control { stack.Add(c); Controls.Add(c); return c; }

        public bool AutoHeight = true;   // false: the owner lays out the children

        protected override void OnLayout(LayoutEventArgs e)
        {
            if (!AutoHeight) { base.OnLayout(e); return; }
            int y = 20;
            foreach (var c in stack)
            {
                if (!c.Visible) continue;
                c.SetBounds(9, y, Width - 18, c.Height);
                y += c.Height + Gap;
            }
            int h = y - Gap + 10;
            if (Height != h) Height = h;
            base.OnLayout(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            Size ts = TextRenderer.MeasureText(Text, Font);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Xp.Round(new Rectangle(0, 6, Width - 1, Height - 7), 3))
            using (var p = new Pen(Xp.GroupEdge)) g.DrawPath(p, path);
            g.SmoothingMode = SmoothingMode.None;
            using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, 6, 0, ts.Width + 2, 14);
            Xp.Text(g, Text, Font, Xp.Legend, new Rectangle(7, 0, ts.Width + 2, 14), TextFormatFlags.Left);
        }
    }

    // One line in a group: a label on the left, a control on the right.
    sealed class XpRow : Control
    {
        public readonly Control Left_, Right_;

        public XpRow(Control left, Control right)
        {
            Left_ = left; Right_ = right;
            BackColor = Xp.Face;
            if (left != null) Controls.Add(left);
            if (right != null) Controls.Add(right);
            Height = Math.Max(left != null ? left.Height : 0, right != null ? right.Height : 0);
        }

        public static Label Label(string text, Color? color = null)
        {
            return new Label { Text = text, AutoSize = true, Font = Xp.Ui, ForeColor = color ?? Xp.Fore, BackColor = Color.Transparent };
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            if (Left_ != null) Left_.Location = new Point(0, (Height - Left_.Height) / 2);
            if (Right_ != null) Right_.Location = new Point(Width - Right_.Width, (Height - Right_.Height) / 2);
            base.OnLayout(e);
        }
    }

    // XP status bar with sunken fields; the first field can show a green block progress bar.
    sealed class XpStatusBar : Control
    {
        public string Message = "";
        public string[] Fields = new string[0];
        public double Progress = -1;     // 0..1, or negative for none

        public XpStatusBar()
        {
            Dock = DockStyle.Bottom;
            Height = 22;
            Font = Xp.Ui;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Xp.Face);
            using (var p = new Pen(Xp.Edge)) g.DrawLine(p, 0, 0, Width, 0);
            int x = Width - 3;
            var widths = new int[Fields.Length];
            for (int i = Fields.Length - 1; i >= 0; i--)
            {
                widths[i] = TextRenderer.MeasureText(Fields[i], Font).Width + 12;
                x -= widths[i] + 2;
                Field(g, new Rectangle(x, 3, widths[i], Height - 5), Fields[i]);
            }
            var main = new Rectangle(2, 3, x - 4, Height - 5);
            Field(g, main, Progress >= 0 ? "" : Message);
            if (Progress >= 0)
            {
                Size ts = TextRenderer.MeasureText(Message, Font);
                Xp.Text(g, Message, Font, Xp.Fore, new Rectangle(main.X + 4, main.Y, ts.Width + 4, main.Height), TextFormatFlags.VerticalCenter);
                var bar = new Rectangle(main.X + ts.Width + 14, main.Y + 2, Math.Min(200, main.Width - ts.Width - 20), main.Height - 4);
                if (bar.Width > 20)
                {
                    using (var b = new SolidBrush(Xp.Field)) g.FillRectangle(b, bar);
                    using (var p = new Pen(Xp.Hex(0x686868))) g.DrawRectangle(p, bar);
                    int fill = (int)((bar.Width - 4) * Math.Min(1, Progress));
                    for (int bx = 0; bx + 6 <= fill; bx += 8)
                        Xp.Vertical(g, new Rectangle(bar.X + 2 + bx, bar.Y + 2, 6, bar.Height - 3),
                                    new[] { Xp.Hex(0xACEDAD), Xp.Hex(0x2BD02F), Xp.Hex(0x2BD02F), Xp.Hex(0x8FE58F) }, new[] { 0f, .4f, .6f, 1f });
                }
            }
            // size grip
            using (var p = new Pen(Xp.Hex(0x555555)))
                for (int i = 0; i < 3; i++) g.DrawLine(p, Width - 3 - i * 4, Height - 2, Width - 2, Height - 3 - i * 4);
        }

        void Field(Graphics g, Rectangle r, string text)
        {
            using (var p = new Pen(Xp.Hex(0x3C3C3C))) g.DrawRectangle(p, r);
            Xp.Text(g, text, Font, Xp.Fore, new Rectangle(r.X + 4, r.Y, r.Width - 6, r.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    // Menus and toolbars in the XP style: beige bars, blue highlight with white text.
    sealed class XpRenderer : ToolStripProfessionalRenderer
    {
        public static readonly XpRenderer Instance = new XpRenderer();

        XpRenderer() : base(new Colors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item.Selected && e.Item.Enabled && (e.Item.IsOnDropDown || e.Item.Owner is MenuStrip)) e.TextColor = Color.White;
            else e.TextColor = e.Item.Enabled ? Xp.Fore : Xp.Disabled;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown) { base.OnRenderToolStripBorder(e); return; }
            using (var p = new Pen(Xp.Edge)) e.Graphics.DrawLine(p, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
        }

        sealed class Colors : ProfessionalColorTable
        {
            public override Color MenuStripGradientBegin { get { return Xp.Face; } }
            public override Color MenuStripGradientEnd { get { return Xp.Face; } }
            public override Color ToolStripGradientBegin { get { return Xp.Face; } }
            public override Color ToolStripGradientMiddle { get { return Xp.Face; } }
            public override Color ToolStripGradientEnd { get { return Xp.Face; } }
            public override Color MenuItemSelected { get { return Xp.Select; } }
            public override Color MenuItemSelectedGradientBegin { get { return Xp.Select; } }
            public override Color MenuItemSelectedGradientEnd { get { return Xp.Select; } }
            public override Color MenuItemPressedGradientBegin { get { return Xp.Select; } }
            public override Color MenuItemPressedGradientEnd { get { return Xp.Select; } }
            public override Color MenuItemBorder { get { return Xp.Select; } }
            public override Color MenuBorder { get { return Xp.Hex(0x4A4A4A); } }
            public override Color ToolStripDropDownBackground { get { return Xp.Hex(0x202020); } }
            public override Color ImageMarginGradientBegin { get { return Xp.Face; } }
            public override Color ImageMarginGradientMiddle { get { return Xp.Face; } }
            public override Color ImageMarginGradientEnd { get { return Xp.Face; } }
            public override Color ButtonSelectedHighlight { get { return Xp.Hex(0x333333); } }
            public override Color ButtonSelectedGradientBegin { get { return Xp.Hex(0x3A3A3A); } }
            public override Color ButtonSelectedGradientMiddle { get { return Xp.Hex(0x333333); } }
            public override Color ButtonSelectedGradientEnd { get { return Xp.Hex(0x2C2C2C); } }
            public override Color ButtonSelectedBorder { get { return Xp.Edge; } }
            public override Color ButtonPressedGradientBegin { get { return Xp.Hex(0x222222); } }
            public override Color ButtonPressedGradientMiddle { get { return Xp.Hex(0x222222); } }
            public override Color ButtonPressedGradientEnd { get { return Xp.Hex(0x222222); } }
            public override Color ButtonPressedBorder { get { return Xp.Edge; } }
            public override Color SeparatorDark { get { return Xp.Edge; } }
            public override Color SeparatorLight { get { return Xp.Hex(0x2A2A2A); } }
            public override Color CheckBackground { get { return Xp.Face; } }
            public override Color CheckSelectedBackground { get { return Xp.Select; } }
            public override Color GripDark { get { return Xp.Face; } }
            public override Color GripLight { get { return Xp.Face; } }
        }
    }
}
