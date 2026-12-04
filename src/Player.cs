// Plays a video as ASCII on a background thread, so the window stays responsive.
// When decoding can't keep up (for example with 4K files) late frames are skipped,
// keeping the preview in real time.

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;

namespace AsciiVideoStudio
{
    sealed class Player : IDisposable
    {
        public IVideoSource Reader;   // created and used only on the player thread (COM objects stay there)
        public readonly object Gate = new object();   // guards Image while it is drawn
        public Bitmap Image;
        public event Action FrameReady;               // raised on the player thread

        readonly AsciiRenderer renderer = new AsciiRenderer();
        readonly Thread thread;
        volatile RenderSettings settings;
        volatile bool paused, dirty, stopping;
        double limit = double.MaxValue;
        double seekTo = -1;
        bool pastLimit;
        public volatile float Position;   // seconds, of the frame on screen

        public void Seek(double seconds) { Interlocked.Exchange(ref seekTo, seconds); dirty = true; }

        // Opens the video on the player thread; throws if it can't be opened.
        public Player(string path, int decodeWidth, RenderSettings settings)
        {
            this.settings = settings.Clone();
            Exception error = null;
            var opened = new ManualResetEvent(false);
            thread = new Thread(() =>
            {
                try { Reader = Media.Open(path, decodeWidth); }
                catch (Exception ex) { error = ex; }
                opened.Set();
                if (error == null) Run();
            }) { IsBackground = true, Name = "player" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
            opened.WaitOne();
            if (error != null) throw error;
        }

        public void Update(RenderSettings s)
        {
            if (s.SpeedPercent != settings.SpeedPercent) resync = true;   // restart the clock at the new speed
            settings = s.Clone(); dirty = true;
        }
        volatile bool resync;
        public bool Paused { get { return paused; } set { paused = value; dirty = true; } }
        public double Limit { set { Interlocked.Exchange(ref limit, value); } }

        void Run()
        {
            var clock = Stopwatch.StartNew();
            long frameTicks = (long)(1e7 / Reader.Fps);
            long startTs = -1;          // video time that matches clock zero
            int skipped = 0;
            bool hasFrame = false;

            try { Loop(clock, frameTicks, ref startTs, ref skipped, ref hasFrame); }
            finally { Reader.Dispose(); }
        }

        void Loop(Stopwatch clock, long frameTicks, ref long startTs, ref int skipped, ref bool hasFrame)
        {
            while (!stopping)
            {
                if (paused && !dirty) { Thread.Sleep(15); startTs = -1; continue; }
                if (resync) { resync = false; startTs = -1; }
                double speed = settings.Speed;
                double seek = Interlocked.Exchange(ref seekTo, -1);
                if (seek >= 0) { Reader.Seek(seek); startTs = -1; hasFrame = false; skipped = 0; pastLimit = seek >= Interlocked.CompareExchange(ref limit, 0, 0); }

                if (!paused || !hasFrame)
                {
                    long ts;
                    // loop at the chosen length, unless the user jumped past it on purpose
                    if (!Reader.ReadFrame(out ts) || (!pastLimit && ts / 1e7 >= Interlocked.CompareExchange(ref limit, 0, 0)))
                    {
                        pastLimit = false;
                        Reader.Rewind();
                        startTs = -1;
                        if (!Reader.ReadFrame(out ts)) { Thread.Sleep(50); continue; }
                    }
                    hasFrame = true;
                    Position = (float)(ts / 1e7);
                    if (startTs < 0) { startTs = ts; clock.Restart(); }
                    long due = (long)((ts - startTs) / speed), now = clock.Elapsed.Ticks;
                    if (now > due + frameTicks / speed && skipped < 8 && !dirty) { skipped++; continue; }   // late: skip
                    skipped = 0;
                    long wait = (due - now) / 10000;
                    if (wait > 0) Thread.Sleep((int)Math.Min(wait, 200));
                }

                dirty = false;
                renderer.Render(Reader.Frame, Reader.Width, Reader.Height, settings);
                lock (Gate)
                {
                    if (Image == null || Image.Width != renderer.OutWidth || Image.Height != renderer.OutHeight)
                    {
                        if (Image != null) Image.Dispose();
                        Image = new Bitmap(renderer.OutWidth, renderer.OutHeight, PixelFormat.Format32bppRgb);
                    }
                    renderer.CopyTo(Image);
                }
                var handler = FrameReady;
                if (handler != null) handler();
            }
        }

        public void Dispose()
        {
            stopping = true;
            thread.Join(2000);
            lock (Gate) { if (Image != null) Image.Dispose(); Image = null; }
        }
    }
}
