// Video decoding (Media Foundation source reader) and MP4 encoding (sink writer).

using System;
using System.Runtime.InteropServices;

namespace AsciiVideoStudio
{
    // Decodes a video into top-down BGRA frames, scaled down to at most `maxWidth` pixels
    // wide (the ASCII grid never needs more), with optional PCM audio for re-encoding.
    sealed class VideoReader : IVideoSource
    {
        IMFSourceReader reader;
        IMFDXGIDeviceManager deviceManager;
        public static bool UseGpu = true;
        int stride;
        public int Width { get; private set; }
        public int Height { get; private set; }
        public int FpsNum { get; private set; }
        public int FpsDen { get; private set; }
        public double Fps { get { return (double)FpsNum / FpsDen; } }
        public double Duration { get; private set; }   // seconds
        public bool HasAudio;
        public IMFMediaType AudioType;     // PCM type of the audio stream, when selected
        public byte[] Frame { get; private set; }      // last decoded frame, BGRA, Width x Height

        public VideoReader(string path, int maxWidth, bool withAudio)
        {
            // Windows 7 has no scaling video processor (and no Direct3D 11 video): fall back to
            // full-size frames decoded on the CPU
            try { Open(path, maxWidth, true); }
            catch (Exception) { Dispose(); Open(path, 0, false); }
            if (withAudio) SelectAudio();
        }

        void Open(string path, int maxWidth, bool scale)
        {
            IMFAttributes attrs;
            MF.Check(MF.MFCreateAttributes(out attrs, 3));
            Guid key = scale ? MF.SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING : MF.SOURCE_READER_ENABLE_VIDEO_PROCESSING;
            attrs.SetUINT32(ref key, 1);
            if (scale)
            {
                // GPU decoding: needs a Direct3D device manager (falls back to the CPU without one)
                if (deviceManager == null && UseGpu)
                {
                    try { deviceManager = MF.CreateDeviceManager(); }
                    catch (Exception) { UseGpu = false; }   // d3d11.dll or MFCreateDXGIDeviceManager missing (Windows 7)
                }
                if (deviceManager != null)
                {
                    Guid hw = MF.READWRITE_ENABLE_HARDWARE_TRANSFORMS, d3d = MF.SOURCE_READER_D3D_MANAGER;
                    attrs.SetUINT32(ref hw, 1);
                    attrs.SetUnknown(ref d3d, deviceManager);
                }
            }
            MF.Check(MF.MFCreateSourceReaderFromURL(path, attrs, out reader));
            MF.Release(attrs);

            reader.SetStreamSelection(MF.AllStreams, false);
            reader.SetStreamSelection(MF.FirstVideoStream, true);
            videoIndex = FindStream(MF.MediaType_Video);

            IMFMediaType native;
            reader.GetNativeMediaType(MF.FirstVideoStream, 0, out native);
            long size = MF.GetLong(native, MF.MT_FRAME_SIZE, 0);
            long rate = MF.GetLong(native, MF.MT_FRAME_RATE, MF.Pack(30, 1));
            MF.Release(native);
            int nw = (int)(size >> 32), nh = (int)(size & 0xFFFFFFFF);
            FpsNum = (int)(rate >> 32); FpsDen = (int)(rate & 0xFFFFFFFF);
            if (FpsNum <= 0 || FpsDen <= 0) { FpsNum = 30; FpsDen = 1; }

            var type = MF.NewType(MF.MediaType_Video, MF.VideoFormat_RGB32);
            if (scale && maxWidth > 0 && nw > maxWidth)
            {
                int w = maxWidth & ~1, h = Math.Max(2, (int)Math.Round((double)w * nh / nw) & ~1);
                MF.Set(type, MF.MT_FRAME_SIZE, MF.Pack(w, h));
            }
            reader.SetCurrentMediaType(MF.FirstVideoStream, IntPtr.Zero, type);
            MF.Release(type);

            IMFMediaType current;
            reader.GetCurrentMediaType(MF.FirstVideoStream, out current);
            size = MF.GetLong(current, MF.MT_FRAME_SIZE, 0);
            Width = (int)(size >> 32); Height = (int)(size & 0xFFFFFFFF);
            stride = MF.GetInt(current, MF.MT_DEFAULT_STRIDE, Width * 4);
            MF.Release(current);
            Frame = new byte[Width * Height * 4];

            var pv = new PropVariant();
            Guid dur = MF.PD_DURATION;
            try { reader.GetPresentationAttribute(MF.MediaSource, ref dur, out pv); Duration = pv.value / 1e7; }
            catch (COMException) { Duration = 0; }
        }

        // the AAC encoder takes 44.1 or 48 kHz stereo 16-bit PCM; ask the reader for one of those
        void SelectAudio()
        {
            if (FindStream(MF.MediaType_Audio) < 0) return;   // the video has no audio
            reader.SetStreamSelection(MF.FirstAudioStream, true);
            foreach (int rate in new[] { 48000, 44100 })
            {
                var t = MF.NewType(MF.MediaType_Audio, MF.AudioFormat_PCM);
                MF.Set(t, MF.MT_AUDIO_NUM_CHANNELS, 2);
                MF.Set(t, MF.MT_AUDIO_SAMPLES_PER_SECOND, rate);
                MF.Set(t, MF.MT_AUDIO_BITS_PER_SAMPLE, 16);
                MF.Set(t, MF.MT_AUDIO_BLOCK_ALIGNMENT, 4);
                MF.Set(t, MF.MT_AUDIO_AVG_BYTES_PER_SECOND, rate * 4);
                try
                {
                    reader.SetCurrentMediaType(MF.FirstAudioStream, IntPtr.Zero, t);
                    reader.GetCurrentMediaType(MF.FirstAudioStream, out AudioType);
                    HasAudio = true;
                    return;
                }
                catch (COMException) { }
                finally { MF.Release(t); }
            }
            reader.SetStreamSelection(MF.FirstAudioStream, false);
        }

        // Reads the next video frame into Frame. Returns false at the end of the video.
        public bool ReadFrame(out long timestamp)
        {
            while (true)
            {
                int actual, flags; IMFSample sample;
                reader.ReadSample(MF.FirstVideoStream, 0, out actual, out flags, out timestamp, out sample);
                if ((flags & MF.EndOfStream) != 0) { MF.Release(sample); return false; }
                if (sample == null) continue;
                CopyFrame(sample);
                MF.Release(sample);
                return true;
            }
        }

        // Reads the next sample of any stream, in time order. Video samples are copied into
        // Frame; audio samples are returned for the writer. Returns false when all selected
        // streams have ended.
        public bool ReadAny(out bool isVideo, out long timestamp, out IMFSample audio)
        {
            audio = null;
            while (true)
            {
                int actual, flags; IMFSample sample;
                reader.ReadSample(MF.AnyStream, 0, out actual, out flags, out timestamp, out sample);
                isVideo = actual == videoIndex;
                if ((flags & MF.EndOfStream) != 0)
                {
                    MF.Release(sample);
                    if (isVideo) return false;   // the video decides where the export ends
                    reader.SetStreamSelection(actual, false);
                    continue;
                }
                if (sample == null) continue;
                if (isVideo) { CopyFrame(sample); MF.Release(sample); }
                else audio = sample;
                return true;
            }
        }

        int videoIndex = -1;
        int FindStream(Guid major)
        {
            for (int i = 0; i < 32; i++)
            {
                IMFMediaType t;
                try { reader.GetNativeMediaType(i, 0, out t); }
                catch (COMException) { return -1; }
                Guid key = MF.MT_MAJOR_TYPE, value;
                bool match = t.GetGUID(ref key, out value) >= 0 && value == major;
                MF.Release(t);
                if (match) return i;
            }
            return -1;
        }

        void CopyFrame(IMFSample sample)
        {
            IMFMediaBuffer buffer;
            sample.ConvertToContiguousBuffer(out buffer);
            IntPtr ptr; int max, len;
            buffer.Lock(out ptr, out max, out len);
            int row = Width * 4, abs = Math.Abs(stride);
            for (int y = 0; y < Height; y++)
            {
                int src = stride >= 0 ? y * abs : (Height - 1 - y) * abs;
                if (src + row <= len) Marshal.Copy(IntPtr.Add(ptr, src), Frame, y * row, row);
            }
            buffer.Unlock();
            MF.Release(buffer);
        }

        public void Rewind() { Seek(0); }

        public void Seek(double seconds)
        {
            Guid format = Guid.Empty;
            var pos = new PropVariant { vt = 20, value = (long)(Math.Max(0, seconds) * 1e7) };   // VT_I8, 100-ns units
            reader.SetCurrentPosition(ref format, ref pos);
        }

        public void Dispose()
        {
            MF.Release(AudioType); AudioType = null;
            MF.Release(reader); reader = null;
            MF.Release(deviceManager); deviceManager = null;
        }
    }

    // Encodes BGRA frames as H.264 into an MP4, optionally with AAC audio.
    sealed class Mp4Writer : IDisposable
    {
        IMFSinkWriter writer;
        int videoStream, audioStream = -1;
        readonly int width, height;
        readonly long frameDuration;

        public Mp4Writer(string path, int width, int height, int fpsNum, int fpsDen, IMFMediaType audioInput)
        {
            this.width = width; this.height = height;
            frameDuration = (long)Math.Round(1e7 * fpsDen / fpsNum);

            IMFAttributes attrs;
            MF.Check(MF.MFCreateAttributes(out attrs, 1));
            Guid noThrottle = MF.SINK_WRITER_DISABLE_THROTTLING;
            attrs.SetUINT32(ref noThrottle, 1);
            MF.Check(MF.MFCreateSinkWriterFromURL(path, IntPtr.Zero, attrs, out writer));
            MF.Release(attrs);

            var output = MF.NewType(MF.MediaType_Video, MF.VideoFormat_H264);
            MF.Set(output, MF.MT_AVG_BITRATE, Math.Max(4000000, width * height * 6));
            MF.Set(output, MF.MT_INTERLACE_MODE, 2);   // progressive
            MF.Set(output, MF.MT_FRAME_SIZE, MF.Pack(width, height));
            MF.Set(output, MF.MT_FRAME_RATE, MF.Pack(fpsNum, fpsDen));
            MF.Set(output, MF.MT_PIXEL_ASPECT_RATIO, MF.Pack(1, 1));
            writer.AddStream(output, out videoStream);
            MF.Release(output);

            var input = MF.NewType(MF.MediaType_Video, MF.VideoFormat_RGB32);
            MF.Set(input, MF.MT_INTERLACE_MODE, 2);
            MF.Set(input, MF.MT_FRAME_SIZE, MF.Pack(width, height));
            MF.Set(input, MF.MT_FRAME_RATE, MF.Pack(fpsNum, fpsDen));
            MF.Set(input, MF.MT_PIXEL_ASPECT_RATIO, MF.Pack(1, 1));
            MF.Set(input, MF.MT_DEFAULT_STRIDE, width * 4);   // top-down rows
            writer.SetInputMediaType(videoStream, input, null);
            MF.Release(input);

            if (audioInput != null)
            {
                int rate = MF.GetInt(audioInput, MF.MT_AUDIO_SAMPLES_PER_SECOND, 48000);
                var aac = MF.NewType(MF.MediaType_Audio, MF.AudioFormat_AAC);
                MF.Set(aac, MF.MT_AUDIO_BITS_PER_SAMPLE, 16);
                MF.Set(aac, MF.MT_AUDIO_SAMPLES_PER_SECOND, rate);
                MF.Set(aac, MF.MT_AUDIO_NUM_CHANNELS, 2);
                MF.Set(aac, MF.MT_AUDIO_AVG_BYTES_PER_SECOND, 24000);   // 192 kbps
                writer.AddStream(aac, out audioStream);
                MF.Release(aac);
                writer.SetInputMediaType(audioStream, audioInput, null);
            }
            writer.BeginWriting();
        }

        public long FrameDuration { get { return frameDuration; } }

        public void WriteFrame(byte[] bgra, int index)
        {
            int length = width * height * 4;
            IMFMediaBuffer buffer;
            MF.Check(MF.MFCreateMemoryBuffer(length, out buffer));
            IntPtr ptr; int max, len;
            buffer.Lock(out ptr, out max, out len);
            Marshal.Copy(bgra, 0, ptr, length);
            buffer.Unlock();
            buffer.SetCurrentLength(length);

            IMFSample sample;
            MF.Check(MF.MFCreateSample(out sample));
            sample.AddBuffer(buffer);
            sample.SetSampleTime(index * frameDuration);
            sample.SetSampleDuration(frameDuration);
            writer.WriteSample(videoStream, sample);
            MF.Release(sample);
            MF.Release(buffer);
        }

        public void WriteAudio(IMFSample sample, long timestamp)
        {
            if (audioStream < 0) return;
            sample.SetSampleTime(timestamp);
            writer.WriteSample(audioStream, sample);
        }

        public void Finish() { writer.Finalize_(); }

        public void Dispose() { MF.Release(writer); writer = null; }
    }
}
