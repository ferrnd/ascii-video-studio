// The main window: menu, toolbar, terminal preview with a seek bar, a side panel of
// grouped settings, and the status bar. Everything uses the XP look from Xp.cs.

using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace AsciiVideoStudio
{
    sealed class MainForm : XpForm
    {
        public const int DecodeWidth = 960;   // frames are decoded at this width; plenty for 320 columns
        static readonly int[] Durations = { 10, 30, 60, 120, 300, 600 };
        static readonly string[] StyleNames = { "vivid", "original", "matrix", "bw", "custom" };

        // character presets for the Custom style (darkest first)
        static readonly string[] PresetNames = { "Classic", "Binary 01", "Blocks", "Dense", "My own" };
        static readonly string[] Presets = {
            AsciiRenderer.DefaultChars,
            " 01",
            " ░▒▓█",
            " .'`^\",:;Il!i><~+_-?][}{1)(|\\/tfjrxnuvczXYUJCLQ0OZmwqpdbkhao*#MW&8%B@$",
        };

        readonly ToolStripMenuItem menuExport = new ToolStripMenuItem("&Export MP4...") { ShortcutKeys = Keys.Control | Keys.E };
        readonly ToolStripMenuItem menuPause = new ToolStripMenuItem("&Pause") { ShortcutKeyDisplayString = "Space" };
        readonly ToolStripButton toolPause = new ToolStripButton("Pause", Icons.Play(true));
        readonly ToolStripButton toolExport = new ToolStripButton("Export MP4", Icons.Film());

        readonly TerminalView terminal = new TerminalView();
        readonly XpSlider seek = new XpSlider(0, 100, 0) { Enabled = false };
        readonly Label timeNow = XpRow.Label("0:00"), timeEnd = XpRow.Label("0:00");

        readonly XpSlider columns = new XpSlider(60, 320, 240);
        readonly Label columnsValue = XpRow.Label("240");
        readonly StyleList style = new StyleList();
        readonly XpButton darkInk = XpButton.ForColor(), brightInk = XpButton.ForColor();
        readonly XpCombo charsPreset = new XpCombo(110);
        readonly XpTextBox chars = new XpTextBox(Xp.Mono);
        readonly XpCheck keepColors = new XpCheck("Keep video colors");
        readonly XpCheck glow = new XpCheck("Glow behind letters");
        readonly XpCheck bgKeep = new XpCheck("Keep original", true), bgRemove = new XpCheck("Remove (black)", true), bgSolid = new XpCheck("Solid color", true);
        readonly XpButton bgColor = XpButton.ForColor();
        readonly XpSlider tolerance = new XpSlider(10, 160, 60);
        readonly Label toleranceValue = XpRow.Label("60");
        readonly XpCheck paint = new XpCheck("Paint subject");
        readonly XpButton paintColor = XpButton.ForColor();
        readonly XpCombo speed = new XpCombo(135);
        static readonly int[] Speeds = { 25, 50, 75, 100, 125, 150, 200, 300 };
        readonly XpCombo format = new XpCombo(135);
        readonly XpCombo length = new XpCombo(135);
        readonly XpCheck audio = new XpCheck("Include audio");
        readonly XpButton export = new XpButton("Export MP4...") { IsDefault = true, Height = 26, Icon = Icons.Film() };
        readonly XpStatusBar status = new XpStatusBar();

        Control[] customRows, toleranceRows;
        readonly Panel side = new Panel { Dock = DockStyle.Right, Width = 246, BackColor = Xp.Face, AutoScroll = true };
        readonly XpGroup previewGroup = new XpGroup("Preview") { AutoHeight = false };
        readonly XpRow seekRow;

        readonly RenderSettings settings = new RenderSettings();
        Player player;
        string videoPath;
        CancellationTokenSource exportCancel;
        bool loading;
        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 150 };

        public MainForm()
        {
            Text = "ASCII";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }   // not available everywhere (Mono)
            Font = Xp.Ui;
            ClientSize = new Size(1180, 780);
            MinimumSize = new Size(900, 620);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;
            KeyPreview = true;

            // ----- menu and toolbar -----
            var menu = new MenuStrip { Renderer = XpRenderer.Instance, Font = Xp.Ui, Padding = new Padding(2, 2, 0, 2) };
            var file = new ToolStripMenuItem("&File");
            file.DropDownItems.Add(new ToolStripMenuItem("&Open...", null, (s, e) => OpenDialog()) { ShortcutKeys = Keys.Control | Keys.O });
            file.DropDownItems.Add(menuExport);
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (s, e) => Close()));
            var view = new ToolStripMenuItem("&View");
            view.DropDownItems.Add(menuPause);
            view.DropDownItems.Add(new ToolStripMenuItem("&Reset settings", null, (s, e) => ApplyDefaults()));
            var help = new ToolStripMenuItem("&Help");
            help.DropDownItems.Add(new ToolStripMenuItem("&About ASCII", null, (s, e) => About()));
            menu.Items.AddRange(new ToolStripItem[] { file, view, help });
            menuExport.Click += (s, e) => ExportClicked();
            menuPause.Click += (s, e) => TogglePause();

            var tools = new ToolStrip { Renderer = XpRenderer.Instance, GripStyle = ToolStripGripStyle.Hidden, Font = Xp.Ui, Padding = new Padding(4, 2, 4, 2), ImageScalingSize = new Size(20, 20) };
            var toolOpen = new ToolStripButton("Open", Icons.Folder(), (s, e) => OpenDialog());
            var toolReset = new ToolStripButton("Reset settings", Icons.Reset(), (s, e) => ApplyDefaults());
            foreach (var b in new[] { toolOpen, toolPause, toolReset, toolExport })
            {
                b.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
                b.ImageScaling = ToolStripItemImageScaling.None;
                b.Padding = new Padding(3, 2, 3, 2);
            }
            toolPause.Click += (s, e) => TogglePause();
            toolExport.Click += (s, e) => ExportClicked();
            tools.Items.AddRange(new ToolStripItem[] { toolOpen, new ToolStripSeparator(), toolPause, toolReset, new ToolStripSeparator(), toolExport });

            // ----- preview -----
            seekRow = new XpRow(timeNow, timeEnd) { Height = 22 };
            seekRow.Controls.Add(seek);
            seekRow.Layout += (s, e) => seek.SetBounds(timeNow.Width + 8, 0, seekRow.Width - timeNow.Width - timeEnd.Width - 16, 22);
            previewGroup.Controls.Add(terminal);
            previewGroup.Controls.Add(seekRow);
            previewGroup.Layout += (s, e) =>
            {
                int w = previewGroup.Width - 18;
                seekRow.SetBounds(9, previewGroup.Height - 32, w, 22);
                terminal.SetBounds(9, 20, w, previewGroup.Height - 20 - 38);
            };
            terminal.Click += (s, e) => TogglePause();
            seek.Released += (s, e) => { if (player != null) player.Seek(seek.Value / 10.0); };
            var scrub = System.Diagnostics.Stopwatch.StartNew();
            seek.ValueChanged += (s, e) =>   // live scrubbing while dragging
            {
                if (player == null || !seek.Dragging || scrub.ElapsedMilliseconds < 120) return;
                scrub.Restart();
                player.Seek(seek.Value / 10.0);
            };
            var body = new Panel { Dock = DockStyle.Fill, BackColor = Xp.Face, Padding = new Padding(8, 6, 8, 8) };
            previewGroup.Dock = DockStyle.Fill;
            body.Controls.Add(previewGroup);

            // ----- settings panel -----
            var detail = new XpGroup("Detail");
            detail.Add(new XpRow(XpRow.Label("Columns:"), columnsValue));
            detail.Add(columns);
            detail.Add(new XpRow(XpRow.Label("Less detail", Color.DimGray), XpRow.Label("More detail", Color.DimGray)));

            var look = new XpGroup("Style");
            look.Add(style);
            look.Add(new XpRow(XpRow.Label("Characters:"), charsPreset));
            look.Add(chars);
            var darkRow = look.Add(new XpRow(XpRow.Label("Dark ink:"), darkInk));
            var brightRow = look.Add(new XpRow(XpRow.Label("Bright ink:"), brightInk));
            look.Add(keepColors);
            look.Add(glow);
            customRows = new Control[] { darkRow, brightRow, keepColors };
            foreach (var n in PresetNames) charsPreset.Items.Add(n);

            var background = new XpGroup("Background");
            background.Add(bgKeep);
            background.Add(bgRemove);
            background.Add(new XpRow(bgSolid, bgColor));
            var tolRow = background.Add(new XpRow(XpRow.Label("Sensitivity:"), toleranceValue));
            background.Add(tolerance);
            toleranceRows = new Control[] { tolRow, tolerance };

            var subject = new XpGroup("Subject");
            subject.Add(new XpRow(paint, paintColor));

            var output = new XpGroup("Export");
            output.Add(new XpRow(XpRow.Label("Speed:"), speed));
            output.Add(new XpRow(XpRow.Label("Format:"), format));
            output.Add(new XpRow(XpRow.Label("Length:"), length));
            output.Add(audio);
            output.Add(export);

            var groups = new XpGroup[] { detail, look, background, subject, output };
            foreach (var g in groups) side.Controls.Add(g);
            side.Layout += (s, e) =>
            {
                int y = 8 - side.VerticalScroll.Value, w = side.ClientSize.Width - 17;
                foreach (var g in groups) { g.SetBounds(9, y, w, g.Height); y += g.Height + 8; }
                side.AutoScrollMinSize = new Size(0, y + side.VerticalScroll.Value);
            };
            side.Paint += (s, e) => { using (var p = new Pen(Xp.Edge)) e.Graphics.DrawLine(p, 0, 0, 0, side.Height); };
            foreach (var g in groups) g.SizeChanged += (s, e) => side.PerformLayout();

            Controls.Add(body);
            Controls.Add(side);
            Controls.Add(status);
            Controls.Add(tools);
            Controls.Add(menu);
            if (TitleBar != null) Controls.Add(TitleBar);
            MainMenuStrip = menu;

            // ----- events -----
            foreach (var b in new[] { darkInk, brightInk, bgColor, paintColor })
            {
                var button = b;
                button.Click += (s, e) => PickColor(button);
            }
            columns.ValueChanged += Changed;
            tolerance.ValueChanged += Changed;
            style.SelectedChanged += Changed;
            foreach (var c in new[] { keepColors, glow, paint }) c.CheckedChanged += Changed;
            var radios = new[] { bgKeep, bgRemove, bgSolid };
            foreach (var r in radios)
            {
                var radio = r;
                radio.CheckedChanged += (s, e) =>
                {
                    if (radio.Checked) foreach (var o in radios) if (o != radio) o.Checked = false;
                    Changed(s, e);
                };
            }
            charsPreset.SelectedIndexChanged += (s, e) =>
            {
                if (loading || charsPreset.SelectedIndex >= Presets.Length) return;
                loading = true;
                chars.Box.Text = Presets[charsPreset.SelectedIndex];
                loading = false;
                ReadSettings();
            };
            chars.Box.TextChanged += (s, e) =>
            {
                if (loading) return;
                int i = Array.IndexOf(Presets, chars.Box.Text);
                loading = true;
                charsPreset.SelectedIndex = i >= 0 ? i : PresetNames.Length - 1;
                loading = false;
                ReadSettings();
            };
            length.SelectedIndexChanged += (s, e) => { if (player != null) player.Limit = Limit; };
            foreach (int sp in Speeds) speed.Items.Add(sp == 100 ? "1x (normal)" : (sp / 100.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x");
            speed.SelectedIndex = Array.IndexOf(Speeds, 100);
            speed.SelectedIndexChanged += (s, e) => { if (!loading) ReadSettings(); };
            format.Items.Add("MP4 video"); format.Items.Add("GIF animation"); format.SelectedIndex = 0;
            format.SelectedIndexChanged += (s, e) => { audio.Enabled = player != null && !IsImage && !AsGif; SetExporting(exportCancel != null); };
            export.Click += (s, e) => ExportClicked();
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Space && !chars.Box.Focused) { TogglePause(); e.Handled = e.SuppressKeyPress = true; }
            };
            foreach (Control c in new Control[] { this, terminal, body, previewGroup, side })
            {
                c.AllowDrop = true;
                c.DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                c.DragDrop += (s, e) => { var files = (string[])e.Data.GetData(DataFormats.FileDrop); if (files.Length > 0) LoadVideo(files[0]); };
            }
            clock.Tick += (s, e) => Tick();
            clock.Start();

            ApplyDefaults();
            SetStatus("Ready");
            UpdateFields();
        }

        // ---------- settings ----------

        void Changed(object sender, EventArgs e) { if (!loading) ReadSettings(); }

        void PickColor(XpButton b)
        {
            // the color applies live while dragging; the picker closes on a click elsewhere
            var picker = new ColorPicker(b.Swatch);
            picker.ColorChanged += c => { b.Swatch = c; b.Invalidate(); ReadSettings(); };
            picker.ShowBelow(b, this);
        }

        // every new video starts from these settings
        void ApplyDefaults()
        {
            var d = new RenderSettings();
            loading = true;
            columns.Value = d.Columns;
            style.Selected = (int)d.Style;
            darkInk.Swatch = d.DarkInk;
            brightInk.Swatch = d.BrightInk;
            chars.Box.Text = d.Characters;
            charsPreset.SelectedIndex = 0;
            keepColors.Checked = d.KeepColors;
            glow.Checked = d.Glow;
            bgKeep.Checked = d.Background == Background.Normal;
            bgRemove.Checked = d.Background == Background.Remove;
            bgSolid.Checked = d.Background == Background.Solid;
            bgColor.Swatch = d.BackgroundColor;
            tolerance.Value = d.Tolerance;
            paint.Checked = d.Recolor;
            paintColor.Swatch = d.RecolorColor;
            audio.Checked = true;
            speed.SelectedIndex = Array.IndexOf(Speeds, d.SpeedPercent);
            loading = false;
            foreach (Control c in side.Controls) c.Invalidate(true);
            ReadSettings();
        }

        void ReadSettings()
        {
            settings.Columns = columns.Value;
            settings.Style = (Style)style.Selected;
            settings.DarkInk = darkInk.Swatch;
            settings.BrightInk = brightInk.Swatch;
            settings.Characters = chars.Box.Text;
            settings.KeepColors = keepColors.Checked;
            settings.Glow = glow.Checked;
            settings.Background = bgSolid.Checked ? Background.Solid : bgRemove.Checked ? Background.Remove : Background.Normal;
            settings.BackgroundColor = bgColor.Swatch;
            settings.Tolerance = tolerance.Value;
            settings.Recolor = paint.Checked;
            settings.RecolorColor = paintColor.Swatch;
            settings.SpeedPercent = speed.SelectedIndex >= 0 ? Speeds[speed.SelectedIndex] : 100;

            columnsValue.Text = columns.Value.ToString();
            toleranceValue.Text = tolerance.Value.ToString();
            style.CustomInk = settings.KeepColors ? Xp.Hex(0xFF7A1A) : settings.BrightInk;
            style.Invalidate();
            bool custom = settings.Style == Style.Custom, keyed = settings.Background != Background.Normal || settings.Recolor;
            foreach (var c in customRows) c.Visible = custom;
            foreach (var c in toleranceRows) c.Visible = keyed;
            bgColor.Enabled = settings.Background == Background.Solid;
            paintColor.Enabled = settings.Recolor;
            darkInk.Enabled = !settings.KeepColors;
            brightInk.Enabled = !settings.KeepColors;
            side.PerformLayout();
            UpdateCommand();
            if (player != null) player.Update(settings);
        }

        // the terminal's command line mirrors the settings
        void UpdateCommand()
        {
            if (videoPath == null) { terminal.Command = "ascii"; terminal.Invalidate(); return; }
            string cmd = "ascii \"" + Path.GetFileName(videoPath) + "\" --cols " + settings.Columns + " --style " + StyleNames[(int)settings.Style];
            if (settings.Background == Background.Remove) cmd += " --bg remove";
            if (settings.Background == Background.Solid) cmd += " --bg " + Hex(settings.BackgroundColor);
            if (settings.Recolor) cmd += " --paint " + Hex(settings.RecolorColor);
            if (!settings.Glow) cmd += " --no-glow";
            if (settings.SpeedPercent != 100) cmd += " --speed " + settings.Speed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x";
            terminal.Command = cmd;
            terminal.Invalidate();
        }

        static string Hex(Color c) { return string.Format("#{0:x2}{1:x2}{2:x2}", c.R, c.G, c.B); }

        // ---------- video ----------

        void OpenDialog()
        {
            using (var dlg = new OpenFileDialog { Filter = "Videos and images|*.mp4;*.mov;*.m4v;*.avi;*.wmv;*.mkv;*.webm;*.png;*.jpg;*.jpeg;*.jfif;*.bmp;*.gif;*.tif;*.tiff|Videos|*.mp4;*.mov;*.m4v;*.avi;*.wmv;*.mkv;*.webm|Images|*.png;*.jpg;*.jpeg;*.jfif;*.bmp;*.gif;*.tif;*.tiff|All files|*.*" })
                if (dlg.ShowDialog(this) == DialogResult.OK) LoadVideo(dlg.FileName);
        }

        public void OpenFile(string path) { LoadVideo(path); }

        void LoadVideo(string path)
        {
            if (exportCancel != null) { SetStatus("Wait for the export to finish."); return; }
            SetStatus("Opening " + Path.GetFileName(path) + "...");
            status.Refresh();
            Player next;
            try { next = new Player(path, DecodeWidth, new RenderSettings()); }
            catch (Exception ex)
            {
                SetStatus("Ready");
                MessageBox.Show(this, "This file can't be opened.\n\n" + ex.Message, "ASCII", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (player != null) player.Dispose();
            player = null;
            videoPath = path;
            ApplyDefaults();   // every new video starts from the default settings
            player = next;
            terminal.Player = player;
            player.FrameReady += () => { try { terminal.BeginInvoke((Action)terminal.Invalidate); } catch (InvalidOperationException) { } };
            FillDurations();
            var reader = player.Reader;
            seek.Enabled = reader.Duration > 0;
            seek.Maximum = Math.Max(1, (int)(reader.Duration * 10));
            seek.Value = 0;
            timeEnd.Text = reader.Duration > 0 ? Time(reader.Duration) : "--:--";
            seekRow.PerformLayout();
            bool image = IsImage;
            if (image) player.Paused = true;   // a still image only re-renders when a setting changes
            format.SelectedIndex = IsGif ? 1 : 0;
            format.Enabled = !image && !IsGif;   // GIFs export as GIF only
            length.Enabled = !image;
            audio.Enabled = !image && !AsGif;
            toolPause.Enabled = menuPause.Enabled = !image;
            SetExporting(false);
            Text = "ASCII - " + Path.GetFileName(path);
            UpdateCommand();
            UpdateFields();
            SetStatus("Ready");
        }

        void FillDurations()
        {
            length.Items.Clear();
            double total = player.Reader.Duration;
            foreach (int d in Durations)
                if (total <= 0 || d < total) length.Items.Add(new DurationItem(d));
            length.Items.Add(new DurationItem(0, total));
            int def = length.Items.Count - 1;
            for (int i = 0; i < length.Items.Count; i++) if (((DurationItem)length.Items[i]).Seconds == 30) def = i;
            length.SelectedIndex = -1;
            length.SelectedIndex = def;
        }

        double Limit
        {
            get
            {
                var item = length.SelectedItem as DurationItem;
                return item == null || item.Seconds == 0 ? double.MaxValue : item.Seconds;
            }
        }

        bool IsImage { get { return player != null && player.Reader is ImageSource; } }
        bool IsGif { get { return player != null && player.Reader is GifSource; } }
        bool AsGif { get { return format.SelectedIndex == 1; } }

        void TogglePause()
        {
            if (player == null || IsImage) return;
            player.Paused = !player.Paused;
            bool playing = !player.Paused;
            toolPause.Text = playing ? "Pause" : "Play";
            toolPause.Image = Icons.Play(playing);
            menuPause.Text = playing ? "&Pause" : "&Play";
            Tick();
        }

        void Tick()
        {
            if (player == null) { terminal.StatusLeft = "[ READY ]"; terminal.StatusRight = ""; return; }
            var r = player.Reader;
            double pos = player.Position;
            if (!seek.Dragging && seek.Enabled) seek.Value = (int)(pos * 10);
            timeNow.Text = Time(seek.Dragging ? seek.Value / 10.0 : pos);
            string left = exportCancel != null ? "[ EXPORTING ]" : player.Paused ? "[ PAUSED ]" : "[ PLAYING ]";
            left += " " + Time(pos) + " / " + (r.Duration > 0 ? Time(r.Duration) : "--:--");
            if (IsImage) left = "[ IMAGE ] " + r.Width + "x" + r.Height;
            int cols = AsciiRenderer.ColumnsFor(settings.Columns, r.Width, r.Height);
            string right = cols + "x" + AsciiRenderer.RowsFor(cols, r.Width, r.Height) + (IsImage ? " chars" : " @ " + r.Fps.ToString("0.##") + " fps");
            if (left != terminal.StatusLeft || right != terminal.StatusRight)
            {
                terminal.StatusLeft = left; terminal.StatusRight = right;
                terminal.Invalidate(new Rectangle(0, terminal.Height - TerminalView.Bar - 3, terminal.Width, TerminalView.Bar + 3));
            }
        }

        static string Time(double s)
        {
            int t = (int)Math.Max(0, s);
            return t >= 3600 ? string.Format("{0}:{1:00}:{2:00}", t / 3600, t / 60 % 60, t % 60) : string.Format("{0}:{1:00}", t / 60, t % 60);
        }

        void UpdateFields()
        {
            if (player == null) { status.Fields = new[] { "Nothing open" }; status.Invalidate(); return; }
            var r = player.Reader;
            if (IsImage) { status.Fields = new[] { r.Width + "x" + r.Height, "Image" }; status.Invalidate(); return; }
            status.Fields = new[] { r.Width + "x" + r.Height + " decoded", r.Fps.ToString("0.##") + " fps", r.Duration > 0 ? r.Duration.ToString("0.#") + " s" : "unknown length" };
            status.Invalidate();
        }

        void About()
        {
            MessageBox.Show(this, "ASCII " + typeof(MainForm).Assembly.GetName().Version.ToString(3) +
                "\n\nTurns videos, GIFs and images into colored ASCII art and exports MP4, GIF or PNG.\nhttps://github.com/ferrnd/ascii-video-studio",
                "About ASCII", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---------- export ----------

        void ExportClicked()
        {
            if (exportCancel != null) { exportCancel.Cancel(); return; }
            if (player == null) { SetStatus("Open a video or an image first."); return; }
            if (IsImage)
            {
                using (var dlg = new SaveFileDialog { Filter = "PNG image|*.png", FileName = Path.GetFileNameWithoutExtension(videoPath) + "_ascii.png" })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    try { SetStatus(ImageSource.ExportPng(player.Reader, dlg.FileName, settings.Clone())); }
                    catch (Exception ex) { SetStatus("Export failed: " + ex.Message); }
                }
                return;
            }

            string path;
            bool gif = AsGif;
            string ext = gif ? "gif" : "mp4";
            using (var dlg = new SaveFileDialog { Filter = gif ? "GIF animation|*.gif" : "MP4 video|*.mp4", FileName = Path.GetFileNameWithoutExtension(videoPath) + "_ascii." + ext })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                path = dlg.FileName;
            }

            var s = settings.Clone();
            double limit = Limit;
            bool withAudio = audio.Checked;
            string source = videoPath;
            exportCancel = new CancellationTokenSource();
            var token = exportCancel.Token;
            SetExporting(true);
            var playing = player.Reader;
            Action<double, double> progress = (done, end) => BeginInvoke((Action)(() =>
            {
                status.Message = string.Format("Exporting... {0:0.0} / {1:0.0} s", done, end);
                status.Progress = end > 0 && end < double.MaxValue ? done / end : 0;
                status.Invalidate();
            }));

            new Thread(() =>
            {
                string result;
                try { result = gif ? GifExport.Run(source, path, s, limit, progress, token) : Media.Export(playing, source, path, s, limit, withAudio, progress, token); }
                catch (Exception ex) { result = "Export failed: " + ex.Message; }
                BeginInvoke((Action)(() =>
                {
                    exportCancel = null;
                    SetExporting(false);
                    SetStatus(result);
                }));
            }) { IsBackground = true }.Start();   // MTA by default, as Media Foundation needs
        }

        void SetExporting(bool on)
        {
            string kind = IsImage ? "PNG" : AsGif ? "GIF" : "MP4";
            export.Text = on ? "Cancel export" : "Export " + kind + "...";
            menuExport.Text = on ? "Cancel &export" : "&Export " + kind + "...";
            toolExport.Text = on ? "Cancel export" : "Export " + kind;
            status.Progress = on ? 0 : -1;
            if (on) status.Message = "Exporting...";
            status.Invalidate();
        }

        void SetStatus(string text) { status.Message = text; status.Invalidate(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (exportCancel != null) exportCancel.Cancel();
            clock.Stop();
            if (player != null) player.Dispose();
            base.OnFormClosing(e);
        }

        sealed class DurationItem
        {
            public readonly int Seconds;
            readonly string text;
            public DurationItem(int seconds, double whole = 0)
            {
                Seconds = seconds;
                if (seconds == 0)
                {
                    int m = (int)(whole / 60), sec = (int)Math.Round(whole % 60);
                    text = whole <= 0 ? "Whole video" : "Whole video (" + (m > 0 ? m + " min " : "") + sec + " s)";
                }
                else text = seconds < 60 ? seconds + " seconds" : seconds / 60 + (seconds == 60 ? " minute" : " minutes");
            }
            public override string ToString() { return text; }
        }
    }
}
