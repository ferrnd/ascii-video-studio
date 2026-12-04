// MP4 export with Media Foundation: decodes the video (and its audio, if wanted),
// renders every frame as ASCII and encodes H.264 + AAC.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace AsciiVideoStudio
{
    static class MFExport
    {
        public static string Run(string source, string path, RenderSettings s, double limit, bool withAudio,
                                 Action<double, double> progress, CancellationToken token)
        {
            bool audioDropped = withAudio && s.SpeedPercent != 100;
            withAudio = withAudio && !audioDropped;   // Media Foundation can't change the audio speed
            using (var r = new VideoReader(source, MainForm.DecodeWidth, withAudio))
            {
                var ascii = new AsciiRenderer();
                int cols = AsciiRenderer.ColumnsFor(s.Columns, r.Width, r.Height);
                int rows = AsciiRenderer.RowsFor(cols, r.Width, r.Height);
                int w = cols * AsciiRenderer.CellW, h = rows * AsciiRenderer.CellH;
                double end = Math.Min(limit, r.Duration > 0 ? r.Duration : limit);
                int index = 0;
                bool cancelled = false;
                IMFMediaType audio = r.HasAudio ? r.AudioType : null;
                int fpsNum, fpsDen, step, seen = 0;
                s.SpeedFps(r.FpsNum, r.FpsDen, out fpsNum, out fpsDen, out step);

                // The H.264 encoder of Windows 7 stops at 1920x1088: if the full size is refused,
                // encode a scaled-down copy that fits.
                Mp4Writer writer;
                Scaler scaler = null;
                try { writer = new Mp4Writer(path, w, h, fpsNum, fpsDen, audio); }
                catch (COMException)
                {
                    TryDelete(path);
                    scaler = new Scaler(w, h, 1920, 1088);
                    writer = new Mp4Writer(path, scaler.Width, scaler.Height, fpsNum, fpsDen, audio);
                }

                using (writer)
                using (scaler)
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
                        if (seen++ % step != 0) continue;
                        ascii.Render(r.Frame, r.Width, r.Height, s);
                        writer.WriteFrame(scaler == null ? ascii.Output : scaler.Scale(ascii), index++);
                        if (index % 10 == 0) progress(ts / 1e7, end);
                    }
                    writer.Finish();
                }
                if (cancelled) { TryDelete(path); return "Export cancelled."; }
                string note = audioDropped ? " (no audio at this speed)" : withAudio && !r.HasAudio ? " (the video has no audio)" : "";
                if (scaler != null) { w = scaler.Width; h = scaler.Height; }
                return string.Format("Saved {0} - {1} frames, {2}x{3}{4}", Path.GetFileName(path), index, w, h, note);
            }
        }

        public static void TryDelete(string path) { try { File.Delete(path); } catch { } }
    }

    // Shrinks rendered ASCII frames to fit a maximum size (even dimensions, for H.264).
    sealed class Scaler : IDisposable
    {
        public readonly int Width, Height;
        readonly Bitmap source, target;
        readonly Graphics g;
        readonly byte[] output;

        public Scaler(int w, int h, int maxW, int maxH)
        {
            double k = Math.Min(1.0, Math.Min((double)maxW / w, (double)maxH / h));
            Width = Math.Max(2, (int)(w * k) & ~1);
            Height = Math.Max(2, (int)(h * k) & ~1);
            source = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            target = new Bitmap(Width, Height, PixelFormat.Format32bppRgb);
            g = Graphics.FromImage(target);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            output = new byte[Width * Height * 4];
        }

        public byte[] Scale(AsciiRenderer ascii)
        {
            ascii.CopyTo(source);
            g.DrawImage(source, 0, 0, Width, Height);
            var data = target.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            for (int y = 0; y < Height; y++)
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), output, y * Width * 4, Width * 4);
            target.UnlockBits(data);
            return output;
        }

        public void Dispose() { g.Dispose(); target.Dispose(); source.Dispose(); }
    }
}
