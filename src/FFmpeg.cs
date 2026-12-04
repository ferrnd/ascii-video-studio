// Video decoding and MP4 export through the ffmpeg command-line tool. Used on Linux,
// and on Windows when Media Foundation is missing or can't open a file.
// Frames travel through pipes as raw BGRA, so no FFmpeg libraries are linked.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace AsciiVideoStudio
{
    static class FFmpeg
    {
        static string exe;
        static bool? available;

        // ffmpeg next to the app, otherwise the one on the PATH
        public static bool Available
        {
            get
            {
                if (available == null)
                {
                    string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Media.IsWindows ? "ffmpeg.exe" : "ffmpeg");
                    exe = File.Exists(local) ? local : "ffmpeg";
                    try
                    {
                        var p = Start("-hide_banner -version", false, true);
                        p.StandardOutput.ReadToEnd();
                        available = p.WaitForExit(10000) && p.ExitCode == 0;
                    }
                    catch (Win32Exception) { available = false; }   // not installed
                }
                return available.Value;
            }
        }

        public static string Quote(string arg) { return "\"" + arg.Replace("\"", "\\\"") + "\""; }

        // Starts ffmpeg. Its log (stderr) is always drained, into `log`, so it can't block.
        public static Process Start(string args, bool input, bool output, Log log = null)
        {
            var p = new Process
            {
                StartInfo = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = input,
                    RedirectStandardOutput = output,
                    RedirectStandardError = true,
                },
            };
            p.Start();
            var l = log ?? new Log();
            var stderr = p.StandardError;
            new Thread(() =>
            {
                string line;
                while ((line = stderr.ReadLine()) != null) l.Add(line);
                l.Ended();
            }) { IsBackground = true }.Start();
            return p;
        }

        // The last lines of an ffmpeg log, with a hook to watch lines as they arrive.
        public sealed class Log
        {
            readonly Queue<string> lines = new Queue<string>();
            public Action<string> OnLine;
            public readonly ManualResetEvent Done = new ManualResetEvent(false);

            public void Add(string line)
            {
                lock (lines) { lines.Enqueue(line); if (lines.Count > 30) lines.Dequeue(); }
                var h = OnLine;
                if (h != null) h(line);
            }

            public void Ended() { Done.Set(); }

            // the most useful line for an error message
            public string LastError()
            {
                lock (lines)
                {
                    string last = null;
                    foreach (var l in lines)
                    {
                        string t = l.Trim();
                        if (t.Length > 0 && !t.StartsWith("frame=") && !t.StartsWith("size=")) last = t;
                    }
                    return last ?? "ffmpeg failed";
                }
            }
        }

        public static void Kill(Process p)
        {
            if (p == null) return;
            try { if (!p.HasExited) p.Kill(); } catch (Exception) { }
            try { p.WaitForExit(2000); p.Dispose(); } catch (Exception) { }
        }

        static string encoderArgs;

        // libx264 when it's there; some Linux distributions only ship OpenH264
        public static string VideoEncoderArgs(int bitrate)
        {
            if (encoderArgs == null)
            {
                var p = Start("-hide_banner -encoders", false, true);
                string list = p.StandardOutput.ReadToEnd();
                p.WaitForExit(10000);
                if (Regex.IsMatch(list, @"\slibx264\s")) encoderArgs = "-c:v libx264 -preset medium -crf 18";
                else if (Regex.IsMatch(list, @"\slibopenh264\s")) encoderArgs = "-c:v libopenh264 -b:v {0}";
                else if (Regex.IsMatch(list, @"\sh264_mf\s")) encoderArgs = "-c:v h264_mf -b:v {0}";
                else encoderArgs = "-c:v mpeg4 -q:v 2";
            }
            return string.Format(encoderArgs, bitrate);
        }
    }

    sealed class FFmpegReader : IVideoSource
    {
        readonly string path;
        readonly int maxWidth;
        Process process;
        Stream output;
        long index;

        public int Width { get; private set; }
        public int Height { get; private set; }
        public int FpsNum { get; private set; }
        public int FpsDen { get; private set; }
        public double Fps { get { return (double)FpsNum / FpsDen; } }
        public double Duration { get; private set; }
        public bool HasAudio { get; private set; }
        public byte[] Frame { get; private set; }

        public FFmpegReader(string path, int maxWidth)
        {
            this.path = path;
            this.maxWidth = maxWidth;
            ReadInfo();
            Start(0);
        }

        // "ffmpeg -i file" describes the file (and complains that no output was given)
        void ReadInfo()
        {
            var log = new FFmpeg.Log();
            var lines = new List<string>();
            log.OnLine = l => { lock (lines) lines.Add(l); };
            var p = FFmpeg.Start("-hide_banner -nostdin -i " + FFmpeg.Quote(path), false, false, log);
            p.WaitForExit(15000);
            log.Done.WaitOne(5000);
            FFmpeg.Kill(p);

            double fps = 0;
            bool video = false;
            lock (lines)
                foreach (string line in lines)
                {
                    var m = Regex.Match(line, @"Duration: (\d+):(\d\d):(\d\d(?:\.\d+)?)");
                    if (m.Success)
                        Duration = int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60
                                 + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                    if (line.Contains("Stream #") && line.Contains("Video:") && !video)
                    {
                        video = true;
                        m = Regex.Match(line, @"([\d.]+) fps");
                        if (!m.Success) m = Regex.Match(line, @"([\d.]+) tbr");
                        if (m.Success) double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out fps);
                    }
                    if (line.Contains("Stream #") && line.Contains("Audio:")) HasAudio = true;
                }
            if (!video) throw new InvalidOperationException(log.LastError());

            // common NTSC rates are exact fractions
            int num, den;
            if (fps <= 0 || fps > 240) { num = 30; den = 1; }
            else if (Math.Abs(fps - 23.976) < 0.01) { num = 24000; den = 1001; }
            else if (Math.Abs(fps - 29.97) < 0.01) { num = 30000; den = 1001; }
            else if (Math.Abs(fps - 59.94) < 0.01) { num = 60000; den = 1001; }
            else { num = (int)Math.Round(fps * 1000); den = 1000; int g = Gcd(num, den); num /= g; den /= g; }
            FpsNum = num; FpsDen = den;
        }

        static int Gcd(int a, int b) { while (b != 0) { int t = a % b; a = b; b = t; } return a; }

        void Start(double from)
        {
            // constant frame rate, at most maxWidth wide, even size, BGRA
            string filter = string.Format(CultureInfo.InvariantCulture,
                "fps={0}/{1},scale=w=trunc(min({2}\\,iw)/2)*2:h=-2,format=bgra", FpsNum, FpsDen, maxWidth);
            var log = new FFmpeg.Log();
            int w = 0, h = 0;
            bool sawOutput = false;
            var sized = new ManualResetEvent(false);
            log.OnLine = line =>
            {
                if (line.StartsWith("Output #")) sawOutput = true;
                if (sawOutput && w == 0 && line.Contains("Video:"))
                {
                    var m = Regex.Match(line, @"[ ,](\d{2,5})x(\d{2,5})[ ,\]]");
                    if (m.Success) { w = int.Parse(m.Groups[1].Value); h = int.Parse(m.Groups[2].Value); sized.Set(); }
                }
            };
            string seek = from > 0 ? string.Format(CultureInfo.InvariantCulture, "-ss {0:0.###} ", from) : "";
            process = FFmpeg.Start("-hide_banner -nostdin " + seek + "-i " + FFmpeg.Quote(path) + " -map 0:v:0 -an -sn -vf \"" + filter +
                                   "\" -f rawvideo -pix_fmt bgra -", false, true, log);
            output = process.StandardOutput.BaseStream;
            if (WaitHandle.WaitAny(new WaitHandle[] { sized, log.Done }, 20000) != 0 || w == 0)
            {
                FFmpeg.Kill(process);
                throw new InvalidOperationException(log.LastError());
            }
            Width = w; Height = h;
            if (Frame == null || Frame.Length != w * h * 4) Frame = new byte[w * h * 4];
            index = (long)Math.Round(from * FpsNum / FpsDen);
        }

        public bool ReadFrame(out long timestamp)
        {
            timestamp = index * 10000000L * FpsDen / FpsNum;
            var frame = Frame;
            int got = 0;
            while (got < frame.Length)
            {
                int n = output.Read(frame, got, frame.Length - got);
                if (n <= 0) return false;
                got += n;
            }
            index++;
            return true;
        }

        public void Rewind() { Seek(0); }

        public void Seek(double seconds)
        {
            FFmpeg.Kill(process);
            Start(Math.Max(0, seconds));
        }

        public void Dispose() { FFmpeg.Kill(process); process = null; }
    }

    static class FFmpegExport
    {
        // atempo takes 0.5 to 2, so other speeds are chained
        static string Atempo(double speed)
        {
            var parts = new System.Collections.Generic.List<string>();
            while (speed > 2) { parts.Add("atempo=2"); speed /= 2; }
            while (speed < 0.5) { parts.Add("atempo=0.5"); speed /= 0.5; }
            parts.Add("atempo=" + speed.ToString("0.####", CultureInfo.InvariantCulture));
            return string.Join(",", parts.ToArray());
        }

        public static string Run(string source, string path, RenderSettings s, double limit, bool withAudio,
                                 Action<double, double> progress, CancellationToken token)
        {
            using (var r = new FFmpegReader(source, MainForm.DecodeWidth))
            {
                var ascii = new AsciiRenderer();
                int cols = AsciiRenderer.ColumnsFor(s.Columns, r.Width, r.Height);
                int rows = AsciiRenderer.RowsFor(cols, r.Width, r.Height);
                int w = cols * AsciiRenderer.CellW, h = rows * AsciiRenderer.CellH;
                double end = Math.Min(limit, r.Duration > 0 ? r.Duration : limit);
                bool audio = withAudio && r.HasAudio;

                var inv = CultureInfo.InvariantCulture;
                int fpsNum, fpsDen, step, seen = 0;
                s.SpeedFps(r.FpsNum, r.FpsDen, out fpsNum, out fpsDen, out step);
                string args = string.Format(inv, "-hide_banner -nostdin -y -f rawvideo -pix_fmt bgra -s {0}x{1} -framerate {2}/{3} -i -",
                                            w, h, fpsNum, fpsDen);
                if (audio)
                {
                    args += string.Format(inv, " -t {0:0.###}", end < double.MaxValue ? end : 1e7) + " -i " + FFmpeg.Quote(source) + " -map 0:v:0 -map 1:a:0 -c:a aac -b:a 192k -shortest";
                    if (s.SpeedPercent != 100) args += " -filter:a " + Atempo(s.Speed);
                }
                else args += " -map 0:v:0";
                if (end < double.MaxValue) args += string.Format(inv, " -t {0:0.###}", end / s.Speed);
                args += " " + FFmpeg.VideoEncoderArgs(Math.Max(4000000, w * h * 6)) + " -pix_fmt yuv420p -movflags +faststart " + FFmpeg.Quote(path);

                var log = new FFmpeg.Log();
                var encoder = FFmpeg.Start(args, true, false, log);
                var input = encoder.StandardInput.BaseStream;
                int index = 0;
                bool cancelled = false;
                try
                {
                    long ts;
                    while (r.ReadFrame(out ts))
                    {
                        if (token.IsCancellationRequested) { cancelled = true; break; }
                        if (ts / 1e7 >= end) break;
                        if (seen++ % step != 0) continue;
                        ascii.Render(r.Frame, r.Width, r.Height, s);
                        input.Write(ascii.Output, 0, ascii.Output.Length);
                        index++;
                        if (index % 10 == 0) progress(ts / 1e7, end);
                    }
                    if (!cancelled) input.Close();
                }
                catch (IOException)   // the encoder quit: its log says why
                {
                    FFmpeg.Kill(encoder);
                    MFExport.TryDelete(path);
                    return "Export failed: " + log.LastError();
                }

                if (cancelled)
                {
                    FFmpeg.Kill(encoder);
                    MFExport.TryDelete(path);
                    return "Export cancelled.";
                }
                encoder.WaitForExit();
                log.Done.WaitOne(5000);
                int code = encoder.ExitCode;
                encoder.Dispose();
                if (code != 0) return "Export failed: " + log.LastError();
                string note = withAudio && !r.HasAudio ? " (the video has no audio)" : "";
                return string.Format("Saved {0} - {1} frames, {2}x{3}{4}", Path.GetFileName(path), index, w, h, note);
            }
        }
    }
}
