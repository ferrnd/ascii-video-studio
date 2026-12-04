// Animated GIFs: GifSource plays one like a video, GifWriter encodes GIF89a files and
// GifExport renders any source (video, GIF) as an animated ASCII GIF.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace AsciiVideoStudio
{
    sealed class GifSource : IVideoSource
    {
        readonly List<byte[]> frames = new List<byte[]>();
        readonly List<long> times = new List<long>();   // start of every frame, 100-ns units
        int index;

        public int Width { get; private set; }
        public int Height { get; private set; }
        public int FpsNum { get; private set; }
        public int FpsDen { get { return 1000; } }
        public double Fps { get { return FpsNum / 1000.0; } }
        public double Duration { get; private set; }
        public byte[] Frame { get; private set; }

        public static bool IsAnimated(string path)
        {
            if (!Path.GetExtension(path).Equals(".gif", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                using (var stream = new MemoryStream(File.ReadAllBytes(path)))
                using (var img = Image.FromStream(stream))
                    return img.GetFrameCount(FrameDimension.Time) > 1;
            }
            catch (Exception) { return false; }
        }

        public GifSource(string path, int maxWidth)
        {
            using (var stream = new MemoryStream(File.ReadAllBytes(path)))
            using (var gif = Image.FromStream(stream))
            {
                int count = gif.GetFrameCount(FrameDimension.Time);
                byte[] delays = null;
                try { delays = gif.GetPropertyItem(0x5100).Value; } catch (Exception) { }

                int w = gif.Width, h = gif.Height;
                if (w > maxWidth) { h = Math.Max(2, (int)Math.Round((double)h * maxWidth / w)); w = maxWidth; }
                Width = w; Height = h;

                long t = 0;
                using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    for (int i = 0; i < count; i++)
                    {
                        gif.SelectActiveFrame(FrameDimension.Time, i);   // GDI+ gives the composed frame
                        g.Clear(Color.Black);
                        g.DrawImage(gif, 0, 0, w, h);
                        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                        var f = new byte[w * h * 4];
                        for (int y = 0; y < h; y++) Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), f, y * w * 4, w * 4);
                        bmp.UnlockBits(data);
                        frames.Add(f);
                        times.Add(t);
                        int cs = delays != null && delays.Length >= i * 4 + 4 ? BitConverter.ToInt32(delays, i * 4) : 10;
                        if (cs < 2) cs = 10;   // what browsers do with 0 and 1
                        t += cs * 100000L;
                    }
                }
                Duration = t / 1e7;
                FpsNum = (int)Math.Round(1000.0 * count / Math.Max(0.01, Duration));
                if (FpsNum < 1000) FpsNum = 1000;
            }
        }

        // centiseconds that frame i stays on screen
        public int Delay(int i) { return (int)(((i + 1 < times.Count ? times[i + 1] : (long)(Duration * 1e7)) - times[i]) / 100000); }
        public int Count { get { return frames.Count; } }

        public bool ReadFrame(out long timestamp)
        {
            timestamp = 0;
            if (index >= frames.Count) return false;
            Frame = frames[index];
            timestamp = times[index];
            index++;
            return true;
        }

        public void Rewind() { index = 0; }

        public void Seek(double seconds)
        {
            long t = (long)(seconds * 1e7);
            index = 0;
            while (index + 1 < times.Count && times[index + 1] <= t) index++;
        }

        public void Dispose() { frames.Clear(); }
    }

    // Writes an animated GIF89a, one local palette of up to 256 colors per frame.
    sealed class GifWriter : IDisposable
    {
        readonly Stream output;
        readonly int width, height;
        readonly byte[] indices;
        readonly int[] counts = new int[32768];
        readonly byte[] lookup = new byte[32768];

        public GifWriter(string path, int width, int height)
        {
            this.width = width; this.height = height;
            indices = new byte[width * height];
            output = new BufferedStream(File.Create(path), 1 << 16);
            Write("GIF89a");
            Short(width); Short(height);
            output.WriteByte(0x00);   // no global palette
            output.WriteByte(0); output.WriteByte(0);
            // loop forever
            output.WriteByte(0x21); output.WriteByte(0xFF); output.WriteByte(11);
            Write("NETSCAPE2.0");
            output.WriteByte(3); output.WriteByte(1); Short(0); output.WriteByte(0);
        }

        // bgra: top-down BGRA, width x height. delay in centiseconds.
        public void WriteFrame(byte[] bgra, int delay)
        {
            int n = width * height;
            Array.Clear(counts, 0, counts.Length);
            for (int i = 0; i < n; i++) counts[Key(bgra, i * 4)]++;

            // the most used colors become the palette
            var used = new List<int>();
            for (int k = 0; k < counts.Length; k++) if (counts[k] > 0) used.Add(k);
            used.Sort((a, b) => counts[b].CompareTo(counts[a]));
            int size = Math.Min(256, used.Count);
            var pal = new int[size * 3];
            for (int i = 0; i < size; i++)
            {
                int k = used[i];
                pal[i * 3] = Expand(k >> 10); pal[i * 3 + 1] = Expand((k >> 5) & 31); pal[i * 3 + 2] = Expand(k & 31);
            }
            foreach (int k in used)
            {
                int r = Expand(k >> 10), g = Expand((k >> 5) & 31), b = Expand(k & 31);
                int best = 0, bestD = int.MaxValue;
                for (int i = 0; i < size; i++)
                {
                    int dr = pal[i * 3] - r, dg = pal[i * 3 + 1] - g, db = pal[i * 3 + 2] - b;
                    int d = dr * dr * 3 + dg * dg * 4 + db * db * 2;
                    if (d < bestD) { bestD = d; best = i; if (d == 0) break; }
                }
                lookup[k] = (byte)best;
            }
            for (int i = 0; i < n; i++) indices[i] = lookup[Key(bgra, i * 4)];

            int bits = 1;
            while ((1 << bits) < size) bits++;
            if (bits < 2) bits = 2;

            // graphic control extension: delay
            output.WriteByte(0x21); output.WriteByte(0xF9); output.WriteByte(4);
            output.WriteByte(0x04); Short(Math.Max(2, delay)); output.WriteByte(0); output.WriteByte(0);
            // image descriptor with a local palette
            output.WriteByte(0x2C); Short(0); Short(0); Short(width); Short(height);
            output.WriteByte((byte)(0x80 | (bits - 1)));
            for (int i = 0; i < (1 << bits); i++)
            {
                if (i < size) { output.WriteByte((byte)pal[i * 3]); output.WriteByte((byte)pal[i * 3 + 1]); output.WriteByte((byte)pal[i * 3 + 2]); }
                else { output.WriteByte(0); output.WriteByte(0); output.WriteByte(0); }
            }
            Lzw(bits);
        }

        static int Key(byte[] p, int o) { return ((p[o + 2] >> 3) << 10) | ((p[o + 1] >> 3) << 5) | (p[o] >> 3); }
        static int Expand(int v) { return (v << 3) | (v >> 2); }

        // LZW with variable code size, as the GIF format wants it
        void Lzw(int minBits)
        {
            output.WriteByte((byte)minBits);
            int clear = 1 << minBits, eoi = clear + 1;
            var table = new Dictionary<int, int>(5003);
            int next = eoi + 1, codeBits = minBits + 1;
            var block = new byte[255];
            int blockLen = 0, acc = 0, accBits = 0;

            Action<int> emit = code =>
            {
                acc |= code << accBits; accBits += codeBits;
                while (accBits >= 8)
                {
                    block[blockLen++] = (byte)acc; acc >>= 8; accBits -= 8;
                    if (blockLen == 255) { output.WriteByte(255); output.Write(block, 0, 255); blockLen = 0; }
                }
            };

            emit(clear);
            int prefix = indices[0];
            for (int i = 1; i < indices.Length; i++)
            {
                int c = indices[i];
                int key = (prefix << 8) | c;
                int found;
                if (table.TryGetValue(key, out found)) { prefix = found; continue; }
                emit(prefix);
                if (next < 4096)
                {
                    table[key] = next++;
                    if (next > (1 << codeBits) && codeBits < 12) codeBits++;
                }
                else
                {
                    emit(clear);
                    table.Clear(); next = eoi + 1; codeBits = minBits + 1;
                }
                prefix = c;
            }
            emit(prefix);
            emit(eoi);
            if (accBits > 0) block[blockLen++] = (byte)acc;
            if (blockLen > 0) { output.WriteByte((byte)blockLen); output.Write(block, 0, blockLen); }
            output.WriteByte(0);
        }

        void Short(int v) { output.WriteByte((byte)v); output.WriteByte((byte)(v >> 8)); }
        void Write(string s) { foreach (char ch in s) output.WriteByte((byte)ch); }

        public void Dispose() { output.WriteByte(0x3B); output.Dispose(); }
    }

    static class GifExport
    {
        const double MaxFps = 15;   // videos are thinned out so the file stays small

        public static string Run(string source, string path, RenderSettings s, double limit,
                                 Action<double, double> progress, CancellationToken token)
        {
            using (var r = Media.Open(source, MainForm.DecodeWidth))
            {
                var ascii = new AsciiRenderer();
                double end = Math.Min(limit, r.Duration > 0 ? r.Duration : limit);
                var gifSource = r as GifSource;
                GifWriter writer = null;
                byte[] pending = null;
                long pendingTs = 0, ts;
                int frames = 0, gifIndex = 0;
                double nextAt = 0;
                try
                {
                    while (r.ReadFrame(out ts))
                    {
                        if (token.IsCancellationRequested) { if (writer != null) writer.Dispose(); writer = null; TryDelete(path); return "Export cancelled."; }
                        double t = ts / 1e7;
                        if (t >= end) break;
                        if (gifSource == null && t + 1e-6 < nextAt) continue;
                        nextAt = t + s.Speed / MaxFps;   // at most MaxFps in the exported time
                        ascii.Render(r.Frame, r.Width, r.Height, s);
                        if (writer == null) writer = new GifWriter(path, ascii.OutWidth, ascii.OutHeight);
                        if (pending != null) writer.WriteFrame(pending, Centis((ts - pendingTs) / s.Speed));
                        pending = (byte[])ascii.Output.Clone();
                        pendingTs = ts;
                        if (gifSource != null) gifIndex++;
                        frames++;
                        if (frames % 5 == 0) progress(t, end);
                    }
                    if (pending == null) return "Export failed: nothing to export.";
                    int last = gifSource != null ? Math.Max(2, (int)Math.Round(gifSource.Delay(gifIndex - 1) / s.Speed)) : Centis(1e7 / Math.Min(MaxFps, r.Fps * s.Speed));
                    writer.WriteFrame(pending, last);
                }
                finally { if (writer != null) writer.Dispose(); }
                return string.Format("Saved {0} - {1} frames, {2:0.0} MB", Path.GetFileName(path), frames, new FileInfo(path).Length / 1048576.0);
            }
        }

        static int Centis(double ticks) { return Math.Max(2, (int)Math.Round(ticks / 100000.0)); }
        static void TryDelete(string path) { try { File.Delete(path); } catch (Exception) { } }
    }
}
