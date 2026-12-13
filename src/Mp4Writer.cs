using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Bean
{
    // The slots below follow IMFAttributes, IMFSample, IMFMediaBuffer, and
    // IMFSinkWriter in the Windows SDK. Each native reference has one owner.
    sealed class Mp4Writer : IFrames
    {
        [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr type);
        [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IntPtr attributes, int initialSize);
        [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(int size, out IntPtr buffer);
        [DllImport("mfplat.dll")] static extern int MFCreateSample(out IntPtr sample);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int MFCreateSinkWriterFromURL(string url, IntPtr stream, IntPtr attributes, out IntPtr writer);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void Copy(IntPtr dest, IntPtr src, UIntPtr bytes);

        delegate int Simple(IntPtr self);
        delegate int SetGuid(IntPtr self, ref Guid key, ref Guid value);
        delegate int DeleteItem(IntPtr self, ref Guid key);
        delegate int SetInt(IntPtr self, ref Guid key, int value);
        delegate int SetLong(IntPtr self, ref Guid key, long value);
        delegate int AddStream(IntPtr self, IntPtr type, out int index);
        delegate int SetInput(IntPtr self, int index, IntPtr type, IntPtr options);
        delegate int PutSample(IntPtr self, int index, IntPtr sample);
        delegate int Lock(IntPtr self, out IntPtr data, IntPtr max, IntPtr length);
        delegate int SetLength(IntPtr self, int length);
        delegate int AddBuffer(IntPtr self, IntPtr buffer);
        delegate int SetTime(IntPtr self, long ticks);

        static T Method<T>(IntPtr self, int slot) where T : class
        {
            IntPtr address = Marshal.ReadIntPtr(Marshal.ReadIntPtr(self), slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }
        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        static void Release(ref IntPtr obj)
        {
            if (obj != IntPtr.Zero) { Marshal.Release(obj); obj = IntPtr.Zero; }
        }
        static void GuidAttr(IntPtr t, string key, string value)
        {
            Guid k = new Guid(key), v = new Guid(value);
            Check(Method<SetGuid>(t, 24)(t, ref k, ref v));
        }
        static void Integer(IntPtr t, string key, int value)
        {
            Guid k = new Guid(key);
            Check(Method<SetInt>(t, 21)(t, ref k, value));
        }
        static void Pair(IntPtr t, string key, int a, int b)
        {
            Guid k = new Guid(key);
            Check(Method<SetLong>(t, 22)(t, ref k, ((long)a << 32) | (uint)b));
        }

        IntPtr writer;
        int stream, audioStream;
        bool started;
        readonly Size size;
        static void Format(IntPtr t, Size size, int fps, string subtype)
        {
            GuidAttr(t, "48eba18e-f8c9-4687-bf11-0a74c9f96a8f", "73646976-0000-0010-8000-00aa00389b71");
            GuidAttr(t, "f7e34c9a-42e8-4714-b74b-cb29d72c35e5", subtype);
            Integer(t, "e2724bb8-e676-4806-b4b2-a8d6efb44ccd", 2);
            Pair(t, "1652c33d-d6b2-4012-b834-72030849a37d", size.Width, size.Height);
            Pair(t, "c459a2e8-3d2c-4e44-b132-fee5156c7bb0", fps, 1);
            Pair(t, "c6376a1e-8d0a-4027-be45-6d9a0ad39bb6", 1, 1);
        }

        static void AudioFormat(IntPtr type, bool aac, int bytesPerSecond)
        {
            GuidAttr(type, "48eba18e-f8c9-4687-bf11-0a74c9f96a8f", "73647561-0000-0010-8000-00aa00389b71");
            GuidAttr(type, "f7e34c9a-42e8-4714-b74b-cb29d72c35e5", aac ?
                "00001610-0000-0010-8000-00aa00389b71" : "00000001-0000-0010-8000-00aa00389b71");
            Integer(type, "37e48bf5-645e-4c5b-89de-ada9e29b696a", 2);
            Integer(type, "5faeeae7-0290-4c31-9e8a-c534f68d9dba", LoopbackCapture.Rate);
            Integer(type, "f2deb57f-40fa-4764-aa33-ed4f2d1ff669", 16);
            Integer(type, "1aab75c8-cfef-451c-ab95-ac034b8e1731", bytesPerSecond);
            if (!aac) Integer(type, "322de230-9eeb-43bd-ab7a-ff412251541d", LoopbackCapture.BlockAlign);
        }

        public Mp4Writer(string path, Size size, int fps, EncodingPreset preset, AudioQuality audio = AudioQuality.Off)
        {
            this.size = size;
            IntPtr output = IntPtr.Zero, input = IntPtr.Zero, parameters = IntPtr.Zero;
            try
            {
                Check(MFStartup(0x20070, 0));
                started = true;
                Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, IntPtr.Zero, out writer));
                Check(MFCreateMediaType(out output));
                Format(output, size, fps, "34363248-0000-0010-8000-00aa00389b71");
                Integer(output, "20332624-fb0d-4d9e-bd0d-cbf6786c102e", preset.NominalBitrate(size));
                Integer(output, "ad76a80b-2d5c-4e0b-b375-64e520137036", 100); // H.264 High Profile
                Check(Method<AddStream>(writer, 3)(writer, output, out stream));
                Check(MFCreateMediaType(out input));
                Format(input, size, fps, "00000016-0000-0010-8000-00aa00389b71");
                Integer(input, "644b4e48-1e02-4516-b0eb-c01ca9d49ac6", size.Width * 4);
                // Set encoder parameters before negotiation. Quality VBR lets an
                // expensive frame use more bits without raising the cost of static scenes.
                Check(MFCreateAttributes(out parameters, 4));
                Integer(parameters, "1c0608e9-370c-4710-8a58-cb6181c42423", 3); // Quality-based VBR
                Integer(parameters, "fcbf57a3-7ea5-4b0c-9644-69b40c39c391", preset.VideoEncoderQuality);
                Integer(parameters, "98332df8-03cd-476b-89fa-3f9e442dec9f", 70); // Motion-search complexity
                // CABAC compresses H.264 symbols without changing the quantizer.
                // Some Windows encoders reject this optional parameter.
                Guid cabac = new Guid("ee6cad62-d305-4248-a50e-e1b255f7caf8");
                Check(Method<SetInt>(parameters, 21)(parameters, ref cabac, 1));
                var setInput = Method<SetInput>(writer, 4);
                if (setInput(writer, stream, input, parameters) < 0)
                {
                    Check(Method<DeleteItem>(parameters, 19)(parameters, ref cabac));
                    Check(setInput(writer, stream, input, parameters));
                }
                if (audio != AudioQuality.Off)
                {
                    Release(ref input); Release(ref output);
                    Check(MFCreateMediaType(out output)); Check(MFCreateMediaType(out input));
                    AudioFormat(output, true, audio == AudioQuality.High ? 24000 : audio == AudioQuality.Balanced ? 16000 : 12000);
                    AudioFormat(input, false, LoopbackCapture.Rate * LoopbackCapture.BlockAlign);
                    Check(Method<AddStream>(writer, 3)(writer, output, out audioStream));
                    Check(Method<SetInput>(writer, 4)(writer, audioStream, input, IntPtr.Zero));
                }
                Check(Method<Simple>(writer, 5)(writer));
            }
            catch { Dispose(); throw; }
            finally { Release(ref parameters); Release(ref input); Release(ref output); }
        }

        public void Write(Bitmap frame, long time, long duration)
        {
            int length = size.Width * size.Height * 4;
            IntPtr buffer = IntPtr.Zero, data;
            try
            {
                Check(MFCreateMemoryBuffer(length, out buffer));
                Check(Method<Lock>(buffer, 3)(buffer, out data, IntPtr.Zero, IntPtr.Zero));
                try
                {
                    BitmapData bits = frame.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                    try
                    {
                        if (bits.Stride == size.Width * 4) Copy(data, bits.Scan0, (UIntPtr)(uint)length);
                        else for (int y = 0; y < size.Height; y++)
                            Copy(IntPtr.Add(data, y * size.Width * 4), IntPtr.Add(bits.Scan0, y * bits.Stride), (UIntPtr)(uint)(size.Width * 4));
                    }
                    finally { frame.UnlockBits(bits); }
                }
                finally { Check(Method<Simple>(buffer, 4)(buffer)); }
                WriteBuffer(buffer, length, stream, time, duration);
            }
            finally { Release(ref buffer); }
        }

        public void WriteAudio(byte[] pcm, long firstFrame, int frames)
        {
            int length = frames * LoopbackCapture.BlockAlign;
            IntPtr buffer = IntPtr.Zero, data;
            try
            {
                Check(MFCreateMemoryBuffer(length, out buffer));
                Check(Method<Lock>(buffer, 3)(buffer, out data, IntPtr.Zero, IntPtr.Zero));
                try { Marshal.Copy(pcm, 0, data, length); }
                finally { Check(Method<Simple>(buffer, 4)(buffer)); }
                long time = SampleTime(firstFrame);
                WriteBuffer(buffer, length, audioStream, time, SampleTime(firstFrame + frames) - time);
            }
            finally { Release(ref buffer); }
        }

        static long SampleTime(long frames)
        {
            return frames / LoopbackCapture.Rate * TimeSpan.TicksPerSecond +
                frames % LoopbackCapture.Rate * TimeSpan.TicksPerSecond / LoopbackCapture.Rate;
        }

        void WriteBuffer(IntPtr buffer, int length, int streamIndex, long time, long duration)
        {
            IntPtr sample = IntPtr.Zero;
            try
            {
                Check(Method<SetLength>(buffer, 6)(buffer, length));
                Check(MFCreateSample(out sample));
                Check(Method<AddBuffer>(sample, 42)(sample, buffer));
                Check(Method<SetTime>(sample, 36)(sample, time));
                Check(Method<SetTime>(sample, 38)(sample, duration));
                Check(Method<PutSample>(writer, 6)(writer, streamIndex, sample));
            }
            finally { Release(ref sample); }
        }
        public void Finish() { Check(Method<Simple>(writer, 11)(writer)); }
        public void Dispose()
        {
            Release(ref writer);
            if (started) { MFShutdown(); started = false; }
        }
    }
}