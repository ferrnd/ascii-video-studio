// Turns a BGRA frame into a colored ASCII image.
//
// The frame is averaged down to one color per character cell. Each cell gets a glyph chosen
// by brightness (after a per-frame contrast stretch) and is painted with that cell's color
// over a soft glow. A plain background can be keyed out by color.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace AsciiVideoStudio
{
    enum Style { Vivid, Original, Matrix, Mono, Custom }
    enum Background { Normal, Remove, Solid }

    sealed class RenderSettings
    {
        public int Columns = 240;
        public Style Style = Style.Vivid;
        public bool Glow = true;
        public Background Background = Background.Normal;
        public Color BackgroundColor = Color.FromArgb(42, 0, 80);
        public int Tolerance = 60;
        public bool Recolor;
        public Color RecolorColor = Color.FromArgb(255, 26, 26);

        // the characters, darkest first (every style); Custom also has a two-color ink ramp
        public string Characters = AsciiRenderer.DefaultChars;
        public Color DarkInk = Color.FromArgb(0, 59, 47);
        public Color BrightInk = Color.FromArgb(0, 255, 208);
        public bool KeepColors;

        // playback speed in percent (100 = normal); applies to the preview and to exports
        public int SpeedPercent = 100;
        public double Speed { get { return SpeedPercent / 100.0; } }

        // frame rate of an export at this speed; above 60 fps only every `step`-th frame is kept
        public void SpeedFps(int fpsNum, int fpsDen, out int num, out int den, out int step)
        {
            step = Math.Max(1, (int)Math.Ceiling(fpsNum * Speed / fpsDen / 60.0 - 1e-9));
            long n = (long)fpsNum * SpeedPercent, d = (long)fpsDen * 100 * step;
            long a = n, b = d; while (b != 0) { long c = a % b; a = b; b = c; }
            n /= a; d /= a;
            while (n > int.MaxValue || d > int.MaxValue) { n /= 2; d /= 2; }
            num = (int)n; den = (int)d;
        }

        public RenderSettings Clone() { return (RenderSettings)MemberwiseClone(); }
    }

    sealed class AsciiRenderer
    {
        public const int CellW = 6, CellH = 11;
        public const string DefaultChars = " .:-=+*xoX#%@";

        static readonly System.Collections.Generic.Dictionary<string, byte[][]> glyphCache =
            new System.Collections.Generic.Dictionary<string, byte[][]>();

        // glyph coverage masks for a character set, built once per set
        static byte[][] GlyphsFor(string chars)
        {
            lock (glyphCache)
            {
                byte[][] g;
                if (!glyphCache.TryGetValue(chars, out g)) glyphCache[chars] = g = BuildGlyphs(chars);
                return g;
            }
        }

        public int Cols, Rows, OutWidth, OutHeight;
        public byte[] Output;          // BGRA, OutWidth x OutHeight

        int[] sumR, sumG, sumB, count, cellOfX;
        byte[] cr, cg, cb, val;
        bool[] subject, raw;
        readonly int[] hist = new int[256];
        int[] key;                     // detected background color (RGB), per video

        public void ResetKey() { key = null; }

        static byte[][] BuildGlyphs(string Chars)
        {
            var glyphs = new byte[Chars.Length][];
            using (var bmp = new Bitmap(CellW, CellH, PixelFormat.Format32bppRgb))
            using (var g = Graphics.FromImage(bmp))
            using (var font = MonoFont(CellH - 1))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                for (int i = 0; i < Chars.Length; i++)
                {
                    g.Clear(Color.Black);
                    g.DrawString(Chars[i].ToString(), font, Brushes.White, -1, -1, StringFormat.GenericTypographic);
                    var a = new byte[CellW * CellH];
                    for (int y = 0; y < CellH; y++)
                        for (int x = 0; x < CellW; x++)
                            a[y * CellW + x] = bmp.GetPixel(x, y).G;
                    glyphs[i] = a;
                }
            }
            return glyphs;
        }

        // Consolas on Windows; elsewhere the system's monospace font (DejaVu Sans Mono on most Linux)
        static Font MonoFont(float size)
        {
            var font = new Font("Consolas", size, GraphicsUnit.Pixel);
            if (font.Name == "Consolas") return font;
            font.Dispose();
            return new Font(FontFamily.GenericMonospace, size, GraphicsUnit.Pixel);
        }

        void Resize(int cols, int rows, int frameW)
        {
            if (cols == Cols && rows == Rows && cellOfX != null && cellOfX.Length == frameW) return;
            Cols = cols; Rows = rows;
            OutWidth = cols * CellW; OutHeight = rows * CellH;
            Output = new byte[OutWidth * OutHeight * 4];
            int n = cols * rows;
            sumR = new int[n]; sumG = new int[n]; sumB = new int[n]; count = new int[n];
            cr = new byte[n]; cg = new byte[n]; cb = new byte[n]; val = new byte[n];
            subject = new bool[n]; raw = new bool[n];
            cellOfX = new int[frameW];
            for (int x = 0; x < frameW; x++) cellOfX[x] = Math.Min(cols - 1, x * cols / frameW);
        }

        // portrait videos use 3/4 of the columns, so a 9:16 clip comes out about 1080 px wide
        public static int ColumnsFor(int columns, int frameW, int frameH)
        {
            return frameW >= frameH ? columns : Math.Max(20, (int)(columns * .75) & ~1);
        }

        public static int RowsFor(int cols, int frameW, int frameH)
        {
            int rows = (int)Math.Round((double)cols * frameH / frameW * CellW / CellH);
            return Math.Max(2, rows & ~1);   // even, so the MP4 height is even
        }

        public unsafe void Render(byte[] frame, int fw, int fh, RenderSettings s)
        {
            int cols = ColumnsFor(s.Columns, fw, fh), rows = RowsFor(cols, fw, fh), n = cols * rows;
            Resize(cols, rows, fw);

            // 1. average the frame down to one color per cell
            Array.Clear(sumR, 0, n); Array.Clear(sumG, 0, n); Array.Clear(sumB, 0, n); Array.Clear(count, 0, n);
            fixed (byte* f = frame)
            fixed (int* sr = sumR, sg = sumG, sb = sumB, cnt = count, cell = cellOfX)
            {
                for (int y = 0; y < fh; y++)
                {
                    int rowCell = Math.Min(rows - 1, y * rows / fh) * cols;
                    byte* p = f + y * fw * 4;
                    for (int x = 0; x < fw; x++, p += 4)
                    {
                        int k = rowCell + cell[x];
                        sb[k] += p[0]; sg[k] += p[1]; sr[k] += p[2]; cnt[k]++;
                    }
                }
            }
            for (int k = 0; k < n; k++)
            {
                int c = Math.Max(1, count[k]);
                cr[k] = (byte)(sumR[k] / c); cg[k] = (byte)(sumG[k] / c); cb[k] = (byte)(sumB[k] / c);
                val[k] = Math.Max(cr[k], Math.Max(cg[k], cb[k]));
            }

            // 2. background key: cells close to the border color are background
            bool masking = s.Background != Background.Normal || s.Recolor;
            if (masking)
            {
                if (key == null) key = DetectKey(cols, rows);
                int t2 = s.Tolerance * s.Tolerance;
                for (int k = 0; k < n; k++)
                {
                    int dr = cr[k] - key[0], dg = cg[k] - key[1], db = cb[k] - key[2];
                    raw[k] = dr * dr + dg * dg + db * db > t2;
                }
                // erosion: trims the bright halo left around the subject
                for (int y = 0; y < rows; y++)
                    for (int x = 0; x < cols; x++)
                    {
                        int k = y * cols + x;
                        subject[k] = x > 0 && y > 0 && x < cols - 1 && y < rows - 1 &&
                                     raw[k] && raw[k - 1] && raw[k + 1] && raw[k - cols] && raw[k + cols];
                    }
            }

            // 3. per-frame contrast stretch, measured on the subject only
            Array.Clear(hist, 0, 256);
            int total = 0;
            for (int k = 0; k < n; k++) if (!masking || subject[k]) { hist[val[k]]++; total++; }
            if (total < 20) { Array.Clear(hist, 0, 256); for (int k = 0; k < n; k++) hist[val[k]]++; total = n; }
            double top = masking ? .92 : .98;
            int lo = 0, hi = 255, acc = 0;
            for (int t = 0; t < 256; t++)
            {
                acc += hist[t];
                if (acc < total * .02) lo = t;
                if (acc < total * top) hi = t;
            }
            float span = Math.Max(hi - lo, 1);

            // 4. draw every cell
            int bgR = s.BackgroundColor.R, bgG = s.BackgroundColor.G, bgB = s.BackgroundColor.B;
            int tR = s.RecolorColor.R, tG = s.RecolorColor.G, tB = s.RecolorColor.B;
            string chars = !string.IsNullOrEmpty(s.Characters) ? s.Characters : DefaultChars;
            if (chars.Length == 1) chars = " " + chars;
            byte[][] glyphs = GlyphsFor(chars);
            int last = chars.Length - 1;
            int dR = s.DarkInk.R, dG = s.DarkInk.G, dB = s.DarkInk.B;
            int iR = s.BrightInk.R - dR, iG = s.BrightInk.G - dG, iB = s.BrightInk.B - dB;
            bool vivid = s.Style == Style.Vivid || (s.Style == Style.Custom && s.KeepColors);
            for (int i = 0; i < 256; i++)   // brightness curves, indexed by the raw cell value
            {
                float v = Math.Min(1f, Math.Max(0f, (i - lo) / span));
                level[i] = v;
                bright[i] = 70 + 185 * (float)Math.Pow(v, .8);
                shade[i] = .4f + .6f * (float)Math.Pow(v, .7);
            }
            fixed (byte* o = Output)
            {
                for (int cy = 0; cy < rows; cy++)
                    for (int cx = 0; cx < cols; cx++)
                    {
                        int k = cy * cols + cx;
                        bool isBg = masking && !subject[k];
                        byte* cell = o + (cy * CellH * OutWidth + cx * CellW) * 4;

                        if (isBg && s.Background == Background.Remove) { Fill(cell, 0, 0, 0); continue; }
                        if (isBg && s.Background == Background.Solid) { Fill(cell, bgR, bgG, bgB); continue; }

                        int vi = val[k];
                        float v = level[vi];
                        int idx = (int)(v * last + .5f);
                        float r = cr[k], g = cg[k], b = cb[k];

                        if (s.Recolor && !isBg)
                        {
                            float sh = shade[vi], w = 60 * sh * sh * sh;
                            r = tR * sh + w; g = tG * sh + w; b = tB * sh + w;
                        }
                        else if (s.Style == Style.Custom && !s.KeepColors) { r = dR + iR * v; g = dG + iG * v; b = dB + iB * v; }
                        else if (vivid)
                        {
                            float mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), avg = (mx + mn) / 2;
                            r = avg + (r - avg) * 1.6f; g = avg + (g - avg) * 1.6f; b = avg + (b - avg) * 1.6f;
                            float scale = bright[vi] / Math.Max(1f, Math.Max(r, Math.Max(g, b)));
                            r *= scale; g *= scale; b *= scale;
                        }
                        else if (s.Style == Style.Matrix) { r = 0; g = 70 + 185 * v; b = 30 * v; }
                        else if (s.Style == Style.Mono) { r = g = b = 70 + 185 * v; }

                        // integer blend: letter color over the glow, by glyph coverage (0..255)
                        int fr = (int)Clamp(r), fg = (int)Clamp(g), fb = (int)Clamp(b);
                        int gl = s.Glow ? (int)(256 * .28f * (.4f + .6f * v)) : 0;
                        int br = fr * gl >> 8, bg = fg * gl >> 8, bb = fb * gl >> 8;
                        byte[] glyph = glyphs[idx];
                        int gi = 0;
                        for (int y = 0; y < CellH; y++)
                        {
                            byte* p = cell + y * OutWidth * 4;
                            for (int x = 0; x < CellW; x++, p += 4)
                            {
                                int a = glyph[gi++];
                                p[0] = (byte)(bb + ((fb - bb) * a >> 8));
                                p[1] = (byte)(bg + ((fg - bg) * a >> 8));
                                p[2] = (byte)(br + ((fr - br) * a >> 8));
                                p[3] = 255;
                            }
                        }
                    }
            }
        }

        readonly float[] level = new float[256], bright = new float[256], shade = new float[256];

        static float Clamp(float x) { return x < 0 ? 0 : x > 255 ? 255 : x; }

        unsafe void Fill(byte* cell, int r, int g, int b)
        {
            for (int y = 0; y < CellH; y++)
            {
                byte* p = cell + y * OutWidth * 4;
                for (int x = 0; x < CellW; x++, p += 4) { p[0] = (byte)b; p[1] = (byte)g; p[2] = (byte)r; p[3] = 255; }
            }
        }

        // median color of the cells along the border
        int[] DetectKey(int cols, int rows)
        {
            var rs = new System.Collections.Generic.List<int>();
            var gs = new System.Collections.Generic.List<int>();
            var bs = new System.Collections.Generic.List<int>();
            Action<int> add = k => { rs.Add(cr[k]); gs.Add(cg[k]); bs.Add(cb[k]); };
            for (int x = 0; x < cols; x++) { add(x); add((rows - 1) * cols + x); }
            for (int y = 0; y < rows; y++) { add(y * cols); add(y * cols + cols - 1); }
            rs.Sort(); gs.Sort(); bs.Sort();
            return new[] { rs[rs.Count / 2], gs[gs.Count / 2], bs[bs.Count / 2] };
        }

        public Color KeyColor { get { return key == null ? Color.Empty : Color.FromArgb(key[0], key[1], key[2]); } }

        // copies the output into a bitmap for display
        public void CopyTo(Bitmap bmp)
        {
            var data = bmp.LockBits(new Rectangle(0, 0, OutWidth, OutHeight), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            for (int y = 0; y < OutHeight; y++)
                System.Runtime.InteropServices.Marshal.Copy(Output, y * OutWidth * 4, IntPtr.Add(data.Scan0, y * data.Stride), OutWidth * 4);
            bmp.UnlockBits(data);
        }
    }
}
