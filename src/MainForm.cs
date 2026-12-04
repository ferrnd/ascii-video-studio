using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace AsciiVideoStudio
{
    sealed class MainForm : Form
    {
        const int DecodeWidth = 960;   // frames are decoded at this width; plenty for 320 columns
        static readonly int[] Durations = { 10, 30, 60, 120, 300, 600 };

        // controls
        readonly Button openButton = new Button { Text = "Open videoâ€¦", AutoSize = true };
        readonly TrackBar columns = new TrackBar { Minimum = 60, Maximum = 320, TickStyle = TickStyle.None, Width = 140 };
        readonly Label columnsLabel = new Label { AutoSize = true };
        readonly ComboBox style = Combo("Vivid color", "Original color", "Matrix", "Black & white");
        readonly CheckBox glow = new CheckBox { Text = "Glow", AutoSize = true };
        readonly ComboBox background = Combo("Normal background", "Remove background", "Solid background");
        readonly Button backgroundColor = ColorButton();
        readonly TrackBar tolerance = new TrackBar { Minimum = 10, Maximum = 160, TickStyle = TickStyle.None, Width = 110 };
        readonly Label toleranceLabel = new Label { AutoSize = true };
        readonly CheckBox recolor = new CheckBox { Text = "Recolor subject", AutoSize = true };
        readonly Button recolorColor = ColorButton();
        readonly ComboBox duration = Combo();
        readonly CheckBox audio = new CheckBox { Text = "Include audio", AutoSize = true };
        readonly Button exportButton = new Button { Text = "Export MP4â€¦", AutoSize = true };
        readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 26, ForeColor = Color.Gray, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0) };
        readonly Preview preview = new Preview();

        // state
        readonly RenderSettings settings = new RenderSettings();
        Player player;
        string videoPath;
        CancellationTokenSource exportCancel;
        bool loadingSettings;

        public MainForm()
        {
            Text = "ASCII Video Studio";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            BackColor = Color.FromArgb(17, 17, 17);
            ForeColor = Color.Gainsboro;
            ClientSize = new Size(1280, 800);
            MinimumSize = new Size(900, 500);
            AllowDrop = true;
            KeyPreview = true;

            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6), WrapContents = true };
            bar.Controls.AddRange(new Control[] {
                openButton,
                Caption("Columns"), columns, columnsLabel,
                style, glow,
                background, backgroundColor, Caption("Tolerance"), tolerance, toleranceLabel,
                recolor, recolorColor,
                Caption("Duration"), duration, audio,
                exportButton,
            });
            foreach (Control c in bar.Controls) c.Margin = new Padding(4, 6, 4, 2);
            Controls.Add(preview);
            Controls.Add(bar);
            Controls.Add(status);

            openButton.Click += (s, e) => OpenDialog();
            exportButton.Click += (s, e) => ExportClicked();
            backgroundColor.Click += (s, e) => PickColor(backgroundColor);
            recolorColor.Click += (s, e) => PickColor(recolorColor);
            foreach (var c in new Control[] { columns, style, glow, background, tolerance, recolor })
                Hook(c);
            preview.Click += (s, e) => TogglePause();
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Space) { TogglePause(); e.Handled = true; } };
            DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            DragDrop += (s, e) => { var files = (string[])e.Data.GetData(DataFormats.FileDrop); if (files.Length > 0) LoadVideo(files[0]); };
            duration.SelectedIndexChanged += (s, e) => { if (player != null) player.Limit = Limit; };

            ApplyDefaults();
            SetStatus("Open a video or drop one onto the window.");
        }

        // ---------- controls ----------

        static Label Caption(string text) { return new Label { Text = text, AutoSize = true, Padding = new Padding(0, 4, 0, 0) }; }

        static ComboBox Combo(params string[] items)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
            c.Items.AddRange(items);
            return c;
        }

        static Button ColorButton() { return new Button { Width = 28, Height = 23, FlatStyle = FlatStyle.Flat, Text = "" }; }

        void Hook(Control c)
        {
            EventHandler changed = (s, e) => { if (!loadingSettings) ReadSettings(); };
            if (c is TrackBar) ((TrackBar)c).ValueChanged += changed;
            else if (c is ComboBox) ((ComboBox)c).SelectedIndexChanged += changed;
            else if (c is CheckBox) ((CheckBox)c).CheckedChanged += changed;
        }

        void PickColor(Button b)
        {
            using (var dlg = new ColorDialog { Color = b.BackColor, FullOpen = true })
                if (dlg.ShowDialog(this) == DialogResult.OK) { b.BackColor = dlg.Color; ReadSettings(); }
        }

        // every new video starts from these settings
        void ApplyDefaults()
        {
            var d = new RenderSettings();
            loadingSettings = true;
            columns.Value = d.Columns;
            style.SelectedIndex = (int)d.Style;
            glow.Checked = d.Glow;
            background.SelectedIndex = (int)d.Background;
            backgroundColor.BackColor = d.BackgroundColor;
            tolerance.Value = d.Tolerance;
            recolor.Checked = d.Recolor;
            recolorColor.BackColor = d.RecolorColor;
            audio.Checked = true;
            loadingSettings = false;
            ReadSettings();
        }

        void ReadSettings()
        {
            settings.Columns = columns.Value;
            settings.Style = (Style)Math.Max(0, style.SelectedIndex);
            settings.Glow = glow.Checked;
            settings.Background = (Background)Math.Max(0, background.SelectedIndex);
            settings.BackgroundColor = backgroundColor.BackColor;
            settings.Tolerance = tolerance.Value;
            settings.Recolor = recolor.Checked;
            settings.RecolorColor = recolorColor.BackColor;
            columnsLabel.Text = columns.Value.ToString();
            toleranceLabel.Text = tolerance.Value.ToString();
            bool keyed = settings.Background != Background.Normal || settings.Recolor;
            tolerance.Enabled = keyed;
            backgroundColor.Visible = settings.Background == Background.Solid;
            recolorColor.Visible = settings.Recolor;
            if (player != null) player.Update(settings);
        }

        // ---------- video ----------

        void OpenDialog()
        {
            using (var dlg = new OpenFileDialog { Filter = "Videos|*.mp4;*.mov;*.m4v;*.avi;*.wmv;*.mkv|All files|*.*" })
                if (dlg.ShowDialog(this) == DialogResult.OK) LoadVideo(dlg.FileName);
        }

        public void OpenFile(string path) { LoadVideo(path); }

        void LoadVideo(string path)
        {
            if (exportCancel != null) { SetStatus("Wait for the export to finish."); return; }
            Player next;
            try { next = new Player(path, DecodeWidth, new RenderSettings()); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not open this video.\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (player != null) player.Dispose();
            player = null;
            videoPath = path;
            ApplyDefaults();   // every new video starts from the default settings
            player = next;
            var reader = player.Reader;
            preview.Player = player;
            player.FrameReady += () => { try { preview.BeginInvoke((Action)preview.Invalidate); } catch (InvalidOperationException) { } };
            FillDurations();
            Text = Path.GetFileName(path) + " â€” ASCII Video Studio";
            SetStatus(string.Format("{0} Â· {1} Â· {2:0.##} fps â€” click the picture or press Space to pause",
                Path.GetFileName(path), reader.Duration > 0 ? reader.Duration.ToString("0.#") + " s" : "unknown length", reader.Fps));
        }

        void FillDurations()
        {
            duration.Items.Clear();
            double length = player.Reader.Duration;
            foreach (int d in Durations)
                if (length <= 0 || d < length) duration.Items.Add(new DurationItem(d));
            duration.Items.Add(new DurationItem(0, length));
            int def = duration.Items.Count - 1;
            for (int i = 0; i < duration.Items.Count; i++) if (((DurationItem)duration.Items[i]).Seconds == 30) def = i;
            duration.SelectedIndex = def;
        }

        double Limit
        {
            get
            {
                var item = duration.SelectedItem as DurationItem;
                return item == null || item.Seconds == 0 ? double.MaxValue : item.Seconds;
            }
        }

        void TogglePause()
        {
            if (player != null) player.Paused = !player.Paused;
        }

        // ---------- export ----------

        void ExportClicked()
        {
            if (exportCancel != null) { exportCancel.Cancel(); return; }
            if (player == null) { SetStatus("Open a video first."); return; }

            string path;
            using (var dlg = new SaveFileDialog
            {
                Filter = "MP4 video|*.mp4",
                FileName = Path.GetFileNameWithoutExtension(videoPath) + "_ascii.mp4",
            })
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
            exportButton.Text = "Cancel export";
            openButton.Enabled = false;

            new Thread(() =>
            {
                string result;
                try { result = Export(source, path, s, limit, withAudio, token); }
                catch (Exception ex) { result = "Export failed: " + ex.Message; }
                BeginInvoke((Action)(() =>
                {
                    exportCancel = null;
                    exportButton.Text = "Export MP4â€¦";
                    openButton.Enabled = true;
                    SetStatus(result);
                }));
            }) { IsBackground = true }.Start();
        }

        string Export(string source, string path, RenderSettings s, double limit, bool withAudio, CancellationToken token)
        {
            using (var r = new VideoReader(source, DecodeWidth, withAudio))
            {
                var ascii = new AsciiRenderer();
                int cols = AsciiRenderer.ColumnsFor(s.Columns, r.Width, r.Height);
                int rows = AsciiRenderer.RowsFor(cols, r.Width, r.Height);
                int w = cols * AsciiRenderer.CellW, h = rows * AsciiRenderer.CellH;
                double end = Math.Min(limit, r.Duration > 0 ? r.Duration : limit);
                int index = 0;
                bool cancelled = false;

                using (var writer = new Mp4Writer(path, w, h, r.FpsNum, r.FpsDen, r.HasAudio ? r.AudioType : null))
                {
                    while (true)
                    {
                        if (token.IsCancellationRequested) { cancelled = true; break; }
                        bool isVideo; long ts; IMFSample audioSample;
                        if (!r.ReadAny(out isVideo, out ts, out audioSample)) break;
                        if (!isVideo)
                        {
                            if (ts / 1e7 < end) writer.WriteAudio(audioSample, ts);
                            MF.Release(audioSample);
                            continue;
                        }
                        if (ts / 1e7 >= end) break;
                        ascii.Render(r.Frame, r.Width, r.Height, s);
                        writer.WriteFrame(ascii.Output, index++);
                        if (index % 10 == 0)
                        {
                            double done = ts / 1e7;
                            BeginInvoke((Action)(() => SetStatus(string.Format("Exportingâ€¦ {0:0.0} / {1:0.0} s", done, end))));
                        }
                    }
                    writer.Finish();
                }
                if (cancelled) { TryDelete(path); return "Export cancelled."; }
                string note = withAudio && !r.HasAudio ? " (the video has no audio)" : "";
                return string.Format("Saved {0} â€” {1} frames, {2}Ã—{3}{4}", Path.GetFileName(path), index, w, h, note);
            }
        }

        static void TryDelete(string path) { try { File.Delete(path); } catch { } }

        void SetStatus(string text) { status.Text = text; }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (exportCancel != null) exportCancel.Cancel();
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
                else text = seconds < 60 ? seconds + " s" : seconds / 60 + " min";
            }
            public override string ToString() { return text; }
        }
    }

    // Shows the player's current ASCII frame scaled to fit, centered on black.
    sealed class Preview : Control
    {
        public Player Player;

        public Preview()
        {
            Dock = DockStyle.Fill;
            BackColor = Color.Black;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.Black);
            var p = Player;
            if (p == null)
            {
                TextRenderer.DrawText(e.Graphics, "Open or drop a video", Font, ClientRectangle,
                    Color.DimGray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            lock (p.Gate)
            {
                var img = p.Image;
                if (img == null) return;
                float scale = Math.Min((float)Width / img.Width, (float)Height / img.Height);
                int w = (int)(img.Width * scale), h = (int)(img.Height * scale);
                e.Graphics.InterpolationMode = scale < 1 ? InterpolationMode.Bilinear : InterpolationMode.NearestNeighbor;
                e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
                e.Graphics.DrawImage(img, (Width - w) / 2, (Height - h) / 2, w, h);
            }
        }
    }
}
