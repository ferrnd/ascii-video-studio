// Minimal Media Foundation interop: just what is needed to decode a video into RGB frames
// and to encode RGB frames (plus optional audio) into an H.264 MP4. Media Foundation ships
// with Windows, so the program needs no codecs or libraries of its own.

using System;
using System.Runtime.InteropServices;

namespace AsciiVideoStudio
{
    static class MF
    {
        public const int Version = 0x00020070;
        public const int FirstVideoStream = unchecked((int)0xFFFFFFFC);
        public const int FirstAudioStream = unchecked((int)0xFFFFFFFD);
        public const int AnyStream = unchecked((int)0xFFFFFFFE);
        public const int AllStreams = unchecked((int)0xFFFFFFFE);
        public const int MediaSource = unchecked((int)0xFFFFFFFF);
        public const int EndOfStream = 0x2;

        public static readonly Guid MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        public static readonly Guid MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        public static readonly Guid MT_FRAME_SIZE = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        public static readonly Guid MT_FRAME_RATE = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        public static readonly Guid MT_PIXEL_ASPECT_RATIO = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        public static readonly Guid MT_INTERLACE_MODE = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        public static readonly Guid MT_AVG_BITRATE = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        public static readonly Guid MT_DEFAULT_STRIDE = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        public static readonly Guid MT_AUDIO_NUM_CHANNELS = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        public static readonly Guid MT_AUDIO_SAMPLES_PER_SECOND = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        public static readonly Guid MT_AUDIO_BITS_PER_SAMPLE = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        public static readonly Guid MT_AUDIO_AVG_BYTES_PER_SECOND = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        public static readonly Guid MT_AUDIO_BLOCK_ALIGNMENT = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d");

        public static readonly Guid MediaType_Video = new Guid("73646976-0000-0010-8000-00AA00389B71");
        public static readonly Guid MediaType_Audio = new Guid("73647561-0000-0010-8000-00AA00389B71");
        public static readonly Guid VideoFormat_RGB32 = new Guid("00000016-0000-0010-8000-00AA00389B71");
        public static readonly Guid VideoFormat_H264 = new Guid("34363248-0000-0010-8000-00AA00389B71");
        public static readonly Guid AudioFormat_PCM = new Guid("00000001-0000-0010-8000-00AA00389B71");
        public static readonly Guid AudioFormat_AAC = new Guid("00001610-0000-0010-8000-00AA00389B71");

        public static readonly Guid SOURCE_READER_ENABLE_VIDEO_PROCESSING = new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
        public static readonly Guid SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING = new Guid("0f81da2c-b537-4672-a8b2-a681b17307a3");
        public static readonly Guid READWRITE_ENABLE_HARDWARE_TRANSFORMS = new Guid("a634a91c-822b-41b9-a494-4de4643612b0");
        public static readonly Guid SINK_WRITER_DISABLE_THROTTLING = new Guid("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");
        public static readonly Guid PD_DURATION = new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a");

        [DllImport("mfplat.dll")] public static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] public static extern int MFShutdown();
        [DllImport("mfplat.dll")] public static extern int MFCreateAttributes(out IMFAttributes attributes, int initialSize);
        [DllImport("mfplat.dll")] public static extern int MFCreateMediaType(out IMFMediaType type);
        [DllImport("mfplat.dll")] public static extern int MFCreateSample(out IMFSample sample);
        [DllImport("mfplat.dll")] public static extern int MFCreateMemoryBuffer(int maxLength, out IMFMediaBuffer buffer);
        [DllImport("mfreadwrite.dll")]
        public static extern int MFCreateSourceReaderFromURL([MarshalAs(UnmanagedType.LPWStr)] string url,
            IMFAttributes attributes, out IMFSourceReader reader);
        [DllImport("mfreadwrite.dll")]
        public static extern int MFCreateSinkWriterFromURL([MarshalAs(UnmanagedType.LPWStr)] string url,
            IntPtr byteStream, IMFAttributes attributes, out IMFSinkWriter writer);

        public static readonly Guid SOURCE_READER_D3D_MANAGER = new Guid("ec822da2-e1e9-4b29-a0d8-563c719f5269");

        [DllImport("mfplat.dll")] public static extern int MFCreateDXGIDeviceManager(out int resetToken, out IMFDXGIDeviceManager manager);
        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, int flags, IntPtr featureLevels,
            int levels, int sdkVersion, out IntPtr device, out int featureLevel, out IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int SetMultithreadProtected(IntPtr self, [MarshalAs(UnmanagedType.Bool)] bool protect);

        // A Direct3D 11 device manager lets the source reader use the GPU's video decoder.
        // Returns null when there is no usable GPU; decoding then runs on the CPU.
        public static IMFDXGIDeviceManager CreateDeviceManager()
        {
            IntPtr device, context; int level;
            const int VideoSupport = 0x800, BgraSupport = 0x20;
            if (D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, VideoSupport | BgraSupport, IntPtr.Zero, 0, 7,
                                  out device, out level, out context) < 0) return null;
            try
            {
                // Media Foundation uses the device from several threads
                Guid iid = new Guid("9B7E4E00-342C-4106-A19F-4F2704F689F0");   // ID3D10Multithread
                IntPtr mt;
                if (Marshal.QueryInterface(device, ref iid, out mt) >= 0)
                {
                    IntPtr fn = Marshal.ReadIntPtr(Marshal.ReadIntPtr(mt), 5 * IntPtr.Size);
                    ((SetMultithreadProtected)Marshal.GetDelegateForFunctionPointer(fn, typeof(SetMultithreadProtected)))(mt, true);
                    Marshal.Release(mt);
                }
                int token; IMFDXGIDeviceManager manager;
                if (MFCreateDXGIDeviceManager(out token, out manager) < 0) return null;
                manager.ResetDevice(device, token);
                return manager;
            }
            catch { return null; }
            finally
            {
                if (context != IntPtr.Zero) Marshal.Release(context);
                Marshal.Release(device);   // the manager keeps its own reference
            }
        }

        public static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        public static long Pack(int hi, int lo) { return ((long)hi << 32) | (uint)lo; }

        public static IMFMediaType NewType(Guid major, Guid subtype)
        {
            IMFMediaType t;
            Check(MFCreateMediaType(out t));
            Guid k1 = MT_MAJOR_TYPE, k2 = MT_SUBTYPE;
            t.SetGUID(ref k1, ref major);
            t.SetGUID(ref k2, ref subtype);
            return t;
        }

        public static void Set(IMFMediaType t, Guid key, int value) { t.SetUINT32(ref key, value); }
        public static void Set(IMFMediaType t, Guid key, long value) { t.SetUINT64(ref key, value); }

        public static int GetInt(IMFMediaType t, Guid key, int fallback)
        {
            int v;
            return t.GetUINT32(ref key, out v) >= 0 ? v : fallback;
        }

        public static long GetLong(IMFMediaType t, Guid key, long fallback)
        {
            long v;
            return t.GetUINT64(ref key, out v) >= 0 ? v : fallback;
        }

        public static void Release(object o) { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public long value;
    }

    // Methods that are never called are declared as placeholders (_xx): only their slot in
    // the COM vtable matters.

    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFAttributes
    {
        void _00(); void _01(); void _02(); void _03();
        [PreserveSig] int GetUINT32(ref Guid key, out int value);
        [PreserveSig] int GetUINT64(ref Guid key, out long value);
        void _06(); void _07(); void _08(); void _09(); void _10(); void _11(); void _12(); void _13(); void _14();
        void _15(); void _16(); void _17();
        void SetUINT32(ref Guid key, int value);
        void SetUINT64(ref Guid key, long value);
        void _20();
        void SetGUID(ref Guid key, ref Guid value);
        void _22(); void _23();
        void SetUnknown(ref Guid key, [MarshalAs(UnmanagedType.IUnknown)] object value);
        void _25(); void _26(); void _27(); void _28(); void _29();
    }

    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaType
    {
        void _00(); void _01(); void _02(); void _03();
        [PreserveSig] int GetUINT32(ref Guid key, out int value);
        [PreserveSig] int GetUINT64(ref Guid key, out long value);
        void _06();
        [PreserveSig] int GetGUID(ref Guid key, out Guid value);
        void _08(); void _09(); void _10(); void _11(); void _12(); void _13(); void _14();
        void _15(); void _16(); void _17();
        void SetUINT32(ref Guid key, int value);
        void SetUINT64(ref Guid key, long value);
        void _20();
        void SetGUID(ref Guid key, ref Guid value);
        void _22(); void _23(); void _24(); void _25(); void _26(); void _27(); void _28(); void _29();
        // IMFMediaType
        void _30(); void _31(); void _32(); void _33(); void _34();
    }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSample
    {
        void _00(); void _01(); void _02(); void _03(); void _04(); void _05(); void _06(); void _07(); void _08(); void _09();
        void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18(); void _19();
        void _20(); void _21(); void _22(); void _23(); void _24(); void _25(); void _26(); void _27(); void _28(); void _29();
        // IMFSample
        void _30(); void _31(); void _32();
        void SetSampleTime(long time);
        void _34();
        void SetSampleDuration(long duration);
        void _36(); void _37();
        void ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
        void AddBuffer(IMFMediaBuffer buffer);
        void _40(); void _41(); void _42(); void _43();
    }

    [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaBuffer
    {
        void Lock(out IntPtr buffer, out int maxLength, out int currentLength);
        void Unlock();
        void _2();
        void SetCurrentLength(int length);
        void _4();
    }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSourceReader
    {
        void _0();
        void SetStreamSelection(int stream, [MarshalAs(UnmanagedType.Bool)] bool selected);
        void GetNativeMediaType(int stream, int index, out IMFMediaType type);
        void GetCurrentMediaType(int stream, out IMFMediaType type);
        void SetCurrentMediaType(int stream, IntPtr reserved, IMFMediaType type);
        void SetCurrentPosition(ref Guid timeFormat, ref PropVariant position);
        void ReadSample(int stream, int flags, out int actualStream, out int streamFlags, out long timestamp, out IMFSample sample);
        void _7(); void _8();
        void GetPresentationAttribute(int stream, ref Guid key, out PropVariant value);
    }

    [ComImport, Guid("eb533d5d-2db6-40f8-97a9-494692014f07"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFDXGIDeviceManager
    {
        void _0(); void _1(); void _2(); void _3();
        void ResetDevice(IntPtr device, int resetToken);
        void _5(); void _6();
    }

    [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSinkWriter
    {
        void AddStream(IMFMediaType targetType, out int stream);
        void SetInputMediaType(int stream, IMFMediaType inputType, IMFAttributes encodingParameters);
        void BeginWriting();
        void WriteSample(int stream, IMFSample sample);
        void _4(); void _5(); void _6(); void _7();
        void Finalize_();
        void _9(); void _10();
    }
}
