using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Bean
{
    enum AudioQuality { Off, Compact, Balanced, High }

    sealed class AudioTrack : IDisposable
    {
        // Map device-clock packets onto the active recording clock. A pause
        // closes a span so playback during the pause can never enter the MP4.
        sealed class Span { public long Wall, Start, End = long.MaxValue; }
        readonly Queue<Span> spans = new Queue<Span>();
        Span running;
        readonly string deviceId;
        LoopbackCapture source;
        // Ignore low-level rounding noise from nominally silent virtual outputs.
        public const int SignalThreshold = 16;
        int peak;
        public bool HasSignal { get; private set; }
        public AudioTrack(string deviceId) { this.deviceId = deviceId; }
        public int TakePeak() { return Interlocked.Exchange(ref peak, 0); }
        long written, retryAfter;
        readonly byte[] pcm = new byte[2048 * LoopbackCapture.BlockAlign];
        public bool HadDeviceError { get; private set; }

        public void Begin(long ticks)
        {
            lock (spans)
            {
                running = new Span { Wall = LoopbackCapture.Now, Start = Frame(ticks) };
                spans.Enqueue(running);
            }
        }

        public void End(long ticks)
        {
            lock (spans)
            {
                if (running != null) { running.End = Frame(ticks); running = null; }
            }
        }

        static long Frame(long ticks) { return LoopbackCapture.Frames(ticks, TimeSpan.TicksPerSecond); }

        public void PollDevice()
        {
            if (source == null && LoopbackCapture.Now < retryAfter) return;
            try
            {
                if (source == null) source = new LoopbackCapture(deviceId);
                source.Poll();
            }
            catch (COMException) { DeviceLost(); }
            catch (UnauthorizedAccessException) { DeviceLost(); }
        }

        void DeviceLost()
        {
            HadDeviceError = true; Dispose();
            retryAfter = LoopbackCapture.Now + 2 * LoopbackCapture.Rate;
        }

        public void Pump(Mp4Writer writer, long finalTicks = -1)
        {
            PollDevice();
            long safeWall = LoopbackCapture.Now - LoopbackCapture.Rate / 10;
            while (true)
            {
                long wall, end;
                lock (spans)
                {
                    if (spans.Count == 0) break;
                    var span = spans.Peek();
                    end = finalTicks >= 0 ? Math.Min(span.End, Frame(finalTicks)) :
                        Math.Min(span.End, span.Start + safeWall - span.Wall);
                    wall = span.Wall + written - span.Start;
                    if (end <= written)
                    {
                        if (span.End > written) break;
                        spans.Dequeue(); continue;
                    }
                }
                WriteRange(writer, wall, end, true);
            }
            if (source != null) source.SkipBefore(safeWall);
            if (finalTicks >= 0) WriteRange(writer, 0, Frame(finalTicks), false);
        }

        void WriteRange(Mp4Writer writer, long wall, long end, bool readPlayback)
        {
            while (written < end)
            {
                int count = (int)Math.Min(pcm.Length / LoopbackCapture.BlockAlign, end - written);
                Array.Clear(pcm, 0, count * LoopbackCapture.BlockAlign);
                if (readPlayback && source != null) source.CopyTo(pcm, wall, count);
                int level = 0;
                for (int i = 0; i < count * LoopbackCapture.BlockAlign; i += 2)
                    level = Math.Max(level, Math.Abs((int)(short)(pcm[i] | pcm[i + 1] << 8)));
                if (level >= SignalThreshold) HasSignal = true;
                if (level > Volatile.Read(ref peak)) Interlocked.Exchange(ref peak, level);
                writer.WriteAudio(pcm, written, count);
                written += count; wall += count;
            }
        }

        public void Dispose() { if (source != null) { source.Dispose(); source = null; } }
    }
}
