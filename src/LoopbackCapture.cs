using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Bean
{
    // WASAPI positions and packet times are mapped into 48 kHz wall-clock frames.
    // Some virtual drivers report a distant clock origin without setting the
    // timestamp error flag. Learn that offset once, retaining the packet spacing.
    sealed class PlaybackClock
    {
        const int Tolerance = LoopbackCapture.Rate * 75 / 1000;
        long correction, previousEnd, nextPosition;
        bool started;

        public long Map(long timestamp, long position, int count, int flags, long estimate)
        {
            bool adjacent = started && (flags & 1) == 0 && position == nextPosition;
            long fallback = adjacent && Math.Abs(previousEnd - estimate) <= Tolerance ? previousEnd : estimate;
            long start;
            if ((flags & 4) != 0 || timestamp <= 0) start = fallback;
            else
            {
                start = timestamp + correction;
                if (Math.Abs(start - estimate) > Tolerance)
                {
                    start = fallback;
                    correction = start - timestamp;
                }
                // Smooth small clock jitter only across contiguous samples.
                if (adjacent && Math.Abs(start - previousEnd) <= 2) start = previousEnd;
            }
            previousEnd = start + count;
            nextPosition = position + count;
            started = true;
            return start;
        }
    }

    // Capture runs on the recorder's worker thread. Windows converts the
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

        sealed class Packet { public long Start, Position; public int Count, Flags; public byte[] Data; }
        readonly PlaybackClock clock = new PlaybackClock();
        readonly List<Packet> batch = new List<Packet>();
        readonly Queue<Packet> packets = new Queue<Packet>();
        IClient client;
        ICapture capture;
        public static long Frames(long ticks, long frequency)
        { return ticks / frequency * Rate + (ticks % frequency * Rate + frequency / 2) / frequency; }
        public static long Now { get { return Frames(Stopwatch.GetTimestamp(), Stopwatch.Frequency); } }

        public LoopbackCapture(string deviceId)
        {
            try
            {
                client = (IClient)PlaybackDevice.Activate(deviceId, typeof(IClient).GUID);
                var format = new WaveFormat { tag = 1, channels = 2, rate = Rate,
                    bytesPerSecond = Rate * BlockAlign, alignment = BlockAlign, bits = 16 };
                const uint loopback = 0x20000, autoConvert = 0x80000000, highQualityResampling = 0x08000000;
                client.Initialize(0, loopback | autoConvert | highQualityResampling, 10000000, 0, ref format, IntPtr.Zero);
                Guid id = typeof(ICapture).GUID;
                client.GetService(ref id, out capture);
                client.Start();
            }
            catch { Dispose(); throw; }
        }

        public void Poll()
        {
            int count, total = 0;
            capture.GetNextPacketSize(out count);
            while (count != 0)
            {
                IntPtr data;
                int flags; long position, qpc;
                capture.GetBuffer(out data, out count, out flags, out position, out qpc);
                try
                {
                    if (count == 0) break;
                    var p = new Packet { Start = Frames(qpc, TimeSpan.TicksPerSecond),
                        Position = position, Count = count, Flags = flags };
                    if ((flags & 2) == 0)
                    {
                        p.Data = new byte[count * BlockAlign];
                        Marshal.Copy(data, p.Data, 0, p.Data.Length);
                    }
                    batch.Add(p);
                    total += count;
                }
                finally { capture.ReleaseBuffer(count); }
                capture.GetNextPacketSize(out count);
            }
            // Backdate the whole batch. Stamping each packet with the poll time
            // would overlap samples whenever a video frame takes longer to encode.
            long estimate = Now - total;
            foreach (var packet in batch)
            {
                packet.Start = clock.Map(packet.Start, packet.Position, packet.Count, packet.Flags, estimate);
                packets.Enqueue(packet);
                estimate += packet.Count;
            }
            batch.Clear();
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
