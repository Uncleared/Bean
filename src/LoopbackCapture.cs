using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Bean
{
    // All WASAPI calls run on the recorder's worker thread. Windows converts the
    // shared render mix to the same stereo PCM format that the AAC encoder consumes.
    sealed class LoopbackCapture : IDisposable
    {
        public const int Rate = 48000, BlockAlign = 4;
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct WaveFormat
        {
            public ushort tag, channels;
            public int rate, bytesPerSecond;
            public ushort alignment, bits, extra;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Devices { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices
        {
            void EnumAudioEndpoints();
            void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            void Activate(ref Guid id, int context, IntPtr options, [MarshalAs(UnmanagedType.Interface)] out IClient client);
        }
        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IClient
        {
            void Initialize(int mode, uint flags, long duration, long periodicity, ref WaveFormat format, IntPtr session);
            void GetBufferSize(); void GetStreamLatency(); void GetCurrentPadding(); void IsFormatSupported();
            void GetMixFormat(); void GetDevicePeriod();
            void Start(); void Stop(); void Reset(); void SetEventHandle();
            void GetService(ref Guid id, [MarshalAs(UnmanagedType.Interface)] out ICapture capture);
        }
        [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICapture
        {
            void GetBuffer(out IntPtr data, out int frames, out int flags, out long devicePosition, out long qpc);
            void ReleaseBuffer(int frames);
            void GetNextPacketSize(out int frames);
        }

        sealed class Packet { public long Start; public int Count; public byte[] Data; }
        readonly Queue<Packet> packets = new Queue<Packet>();
        IClient client;
        ICapture capture;
        long previousEnd;
        public static long Frames(long ticks, long frequency)
        { return ticks / frequency * Rate + (ticks % frequency * Rate + frequency / 2) / frequency; }
        public static long Now { get { return Frames(Stopwatch.GetTimestamp(), Stopwatch.Frequency); } }

        public LoopbackCapture()
        {
            var devices = (IDevices)new Devices();
            IDevice device = null;
            try
            {
                devices.GetDefaultAudioEndpoint(0, 0, out device);
                Guid id = typeof(IClient).GUID;
                device.Activate(ref id, 23, IntPtr.Zero, out client);
                var format = new WaveFormat { tag = 1, channels = 2, rate = Rate,
                    bytesPerSecond = Rate * BlockAlign, alignment = BlockAlign, bits = 16 };
                const uint loopback = 0x20000, autoConvert = 0x80000000, highQualityResampling = 0x08000000;
                client.Initialize(0, loopback | autoConvert | highQualityResampling, 10000000, 0, ref format, IntPtr.Zero);
                id = typeof(ICapture).GUID;
                client.GetService(ref id, out capture);
                client.Start();
            }
            catch { Dispose(); throw; }
            finally
            {
                if (device != null) Marshal.ReleaseComObject(device);
                Marshal.ReleaseComObject(devices);
            }
        }

        public void Poll()
        {
            int count;
            capture.GetNextPacketSize(out count);
            while (count != 0)
            {
                IntPtr data;
                int flags; long position, qpc;
                capture.GetBuffer(out data, out count, out flags, out position, out qpc);
                try
                {
                    if (count == 0) break;
                    long start = Frames(qpc, TimeSpan.TicksPerSecond);
                    if ((flags & 4) != 0) start = previousEnd > 0 && (flags & 1) == 0 ? previousEnd : Now - count;
                    if (Math.Abs(start - previousEnd) <= 2) start = previousEnd;
                    var p = new Packet { Start = start, Count = count };
                    if ((flags & 2) == 0)
                    {
                        p.Data = new byte[count * BlockAlign];
                        Marshal.Copy(data, p.Data, 0, p.Data.Length);
                    }
                    packets.Enqueue(p);
                    previousEnd = start + count;
                }
                finally { capture.ReleaseBuffer(count); }
                capture.GetNextPacketSize(out count);
            }
        }

        public void SkipBefore(long wall)
        {
            while (packets.Count > 0 && packets.Peek().Start + packets.Peek().Count <= wall) packets.Dequeue();
        }

        public void CopyTo(byte[] target, long wall, int count)
        {
            SkipBefore(wall);
            foreach (var p in packets)
            {
                if (p.Start >= wall + count) break;
                long from = Math.Max(wall, p.Start), to = Math.Min(wall + count, p.Start + p.Count);
                if (to > from && p.Data != null)
                    Buffer.BlockCopy(p.Data, (int)(from - p.Start) * BlockAlign, target, (int)(from - wall) * BlockAlign, (int)(to - from) * BlockAlign);
            }
        }

        public void Dispose()
        {
            if (capture != null) { Marshal.ReleaseComObject(capture); capture = null; }
            if (client != null) { Marshal.ReleaseComObject(client); client = null; }
        }
    }
}
