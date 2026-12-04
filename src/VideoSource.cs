// Chooses how videos are decoded and encoded.
//
// Windows: Media Foundation, which ships with Windows 7 and later. If it is missing
//          (Windows "N" editions) or can't open a file, FFmpeg is used when it is installed.
// Linux:   FFmpeg (the app runs there with Mono).
//
// Methods that touch Media Foundation types are kept apart (NoInlining) so that Mono
// on Linux never has to load them.

using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace AsciiVideoStudio
{
    // A decoded video: top-down BGRA frames scaled down to at most the requested width.
    interface IVideoSource : IDisposable
    {
        int Width { get; }
        int Height { get; }
        int FpsNum { get; }
        int FpsDen { get; }
        double Fps { get; }
        double Duration { get; }       // seconds, 0 when unknown
        byte[] Frame { get; }          // last decoded frame
        bool ReadFrame(out long timestamp);   // 100-ns units; false at the end
        void Rewind();
        void Seek(double seconds);
    }

    static class Media
    {
        public static readonly bool IsWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        public static bool MediaFoundation;   // set by Startup

        public static void Startup()
        {
            if (Environment.GetEnvironmentVariable("ASCII_VIDEO_BACKEND") == "ffmpeg") return;
            if (IsWindows) MediaFoundation = StartMF();
        }

        public static void Shutdown() { if (MediaFoundation) StopMF(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool StartMF()
        {
            try { return MF.MFStartup(MF.Version, 0) >= 0; }
            catch (Exception) { return false; }   // mfplat.dll missing
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void StopMF() { MF.MFShutdown(); }

        // Must be called on the thread that will read from the source (an MTA thread).
        public static IVideoSource Open(string path, int maxWidth)
        {
            if (GifSource.IsAnimated(path)) return new GifSource(path, maxWidth);
            if (ImageSource.IsImage(path)) return new ImageSource(path, maxWidth);
            if (MediaFoundation)
            {
                try { return OpenMF(path, maxWidth); }
                catch (Exception)
                {
                    if (!FFmpeg.Available) throw;
                }
            }
            if (!FFmpeg.Available)
                throw new InvalidOperationException(IsWindows
                    ? "Windows can't decode videos here. Install the Media Feature Pack, or put ffmpeg.exe next to the app."
                    : "FFmpeg is needed to read videos. Install it with your package manager (for example: sudo apt install ffmpeg).");
            return new FFmpegReader(path, maxWidth);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static IVideoSource OpenMF(string path, int maxWidth) { return new VideoReader(path, maxWidth, false); }

        // Renders `source` as ASCII into an MP4, with the backend that opened `playing`.
        // Returns a status message.
        public static string Export(IVideoSource playing, string source, string path, RenderSettings s, double limit,
                                    bool withAudio, Action<double, double> progress, CancellationToken token)
        {
            if (!(playing is FFmpegReader)) return ExportMF(source, path, s, limit, withAudio, progress, token);
            return FFmpegExport.Run(source, path, s, limit, withAudio, progress, token);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static string ExportMF(string source, string path, RenderSettings s, double limit, bool withAudio,
                               Action<double, double> progress, CancellationToken token)
        {
            return MFExport.Run(source, path, s, limit, withAudio, progress, token);
        }
    }
}
