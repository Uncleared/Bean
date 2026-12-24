using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Bean
{
    interface IFrames : IDisposable
    {
        void Write(Bitmap frame, long time, long duration);
        void Finish();
    }

    sealed class DesktopFrame : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct CursorInfo { public int length, flags; public IntPtr cursor; public Point position; }
        [StructLayout(LayoutKind.Sequential)] struct IconInfo { public int icon, hotX, hotY; public IntPtr mask, color; }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo cursor);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr cursor, out IconInfo info);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        readonly Rectangle region;
        readonly Bitmap raw;
        readonly Graphics source;
        // Keep the last accepted image until a new grab has survived a pause/stop check.
        readonly Bitmap[] images = new Bitmap[2];
        readonly Graphics[] targets = new Graphics[2];
        int active;
        public Bitmap Image { get { return images[active]; } }

        public DesktopFrame(Rectangle region, Size size)
        {
            this.region = region;
            if (size != region.Size)
            {
                raw = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppRgb);
                source = Graphics.FromImage(raw);
            }
            for (int i = 0; i < images.Length; i++)
            {
                images[i] = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
                targets[i] = Graphics.FromImage(images[i]);
                if (source == null) continue;
                targets[i].InterpolationMode = InterpolationMode.Bilinear;
                targets[i].PixelOffsetMode = PixelOffsetMode.Half;
                targets[i].CompositingMode = CompositingMode.SourceCopy;
            }
        }

        public void Accept() { active = 1 - active; }

        public void Grab()
        {
            var target = targets[1 - active];
            var screen = source ?? target;
            screen.CopyFromScreen(region.Location, Point.Empty, region.Size, CopyPixelOperation.SourceCopy);
            var cursor = new CursorInfo(); cursor.length = Marshal.SizeOf(cursor);
            IconInfo icon;
            if (GetCursorInfo(ref cursor) && cursor.flags == 1 && GetIconInfo(cursor.cursor, out icon))
            {
                IntPtr dc = screen.GetHdc();
                try { DrawIconEx(dc, cursor.position.X - region.X - icon.hotX, cursor.position.Y - region.Y - icon.hotY,
                    cursor.cursor, 0, 0, 0, IntPtr.Zero, 3); }
                finally
                {
                    screen.ReleaseHdc(dc);
                    if (icon.mask != IntPtr.Zero) DeleteObject(icon.mask);
                    if (icon.color != IntPtr.Zero) DeleteObject(icon.color);
                }
            }
            if (raw != null) target.DrawImage(raw, new Rectangle(Point.Empty, Image.Size), 0, 0, raw.Width, raw.Height, GraphicsUnit.Pixel);
        }
        public void Dispose()
        {
            if (source != null) { source.Dispose(); raw.Dispose(); }
            foreach (var target in targets) target.Dispose();
            foreach (var image in images) image.Dispose();
        }
    }

    sealed class Recording
    {
        readonly object gate = new object();
        readonly Stopwatch clock = new Stopwatch();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetDiskFreeSpaceEx(string folder, out ulong free, IntPtr capacity, IntPtr totalFree);
        bool stopping, paused, ready;
        int pauseGeneration;
        AudioTrack audioTrack;
        public bool AudioUnavailable { get; private set; }
        public bool AudioSilent { get; private set; }
        public int TakeAudioPeak() { lock (gate) return audioTrack == null ? 0 : audioTrack.TakePeak(); }
        public string FinalPath { get; private set; }
        public string PartialPath { get; private set; }
        public bool LowSpace { get; private set; }
        public TimeSpan Elapsed { get { lock (gate) return clock.Elapsed; } }
        public bool Paused { get { lock (gate) return paused; } }

        public void Pause(bool value)
        {
            lock (gate)
            {
                if (stopping || paused == value) return;
                paused = value;
                if (value)
                {
                    pauseGeneration++;
                    clock.Stop();
                    if (audioTrack != null) audioTrack.End(clock.Elapsed.Ticks);
                }
                else if (ready)
                {
                    if (audioTrack != null) audioTrack.Begin(clock.Elapsed.Ticks);
                    clock.Start();
                }
                Monitor.PulseAll(gate);
            }
        }
        public void Stop()
        {
            lock (gate)
            {
                stopping = true; clock.Stop();
                if (audioTrack != null) audioTrack.End(clock.Elapsed.Ticks);
                Monitor.PulseAll(gate);
            }
        }
        internal static Size OutputSize(Size input, bool gif, EncodingPreset preset)
        {
            double scale = Math.Min(1, (double)(gif ? preset.GifEdge : preset.VideoEdge) / Math.Max(input.Width, input.Height));
            int min = gif ? 2 : 16;
            return new Size(Math.Max(min, (int)(input.Width * scale) / 2 * 2), Math.Max(min, (int)(input.Height * scale) / 2 * 2));
        }
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint milliseconds);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint milliseconds);

        public Task Start(Rectangle region, bool gif, string folder, Quality quality, bool video60Fps, int gifColors, bool gifDither, GifOptimization optimization, AudioQuality audioQuality, string audioDeviceId = "")
        {
            string name = "Bean " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + " " + Guid.NewGuid().ToString("N").Substring(0, 8);
            string ext = gif ? ".gif" : ".mp4";
            FinalPath = Path.Combine(folder, name + ext);
            PartialPath = Path.Combine(folder, name + ".recording" + ext);
            return Task.Run(delegate
            {
                Directory.CreateDirectory(folder);
                var preset = EncodingPreset.For(quality);
                var size = OutputSize(region.Size, gif, preset);
                int fps = preset.FrameRate(gif, video60Fps);
                using (var frame = new DesktopFrame(region, size))
                using (var audio = !gif && audioQuality != AudioQuality.Off ? new AudioTrack(audioDeviceId) : null)
                using (var encoder = gif ? (IFrames)new GifWriter(PartialPath, size, gifColors, gifDither, optimization) : new Mp4Writer(PartialPath, size, fps, preset, audioQuality))
                {
                    if (StartClock(frame, audio)) Capture(frame, audio, encoder, fps, folder);
                    else FinalPath = null;
                }
                if (FinalPath == null) File.Delete(PartialPath);
                else File.Move(PartialPath, FinalPath);
            });
        }

        bool StartClock(DesktopFrame frame, AudioTrack audio)
        {
            if (audio != null) audio.PollDevice();
            while (true)
            {
                int generation;
                lock (gate)
                {
                    while (paused && !stopping) Monitor.Wait(gate);
                    if (stopping) return false;
                    generation = pauseGeneration;
                }
                frame.Grab();
                lock (gate)
                {
                    if (stopping) return false;
                    if (generation != pauseGeneration) continue;
                    frame.Accept();
                    audioTrack = audio; ready = true;
                    if (audio != null) audio.Begin(0);
                    clock.Start();
                    return true;
                }
            }
        }

        void Capture(DesktopFrame frame, AudioTrack audio, IFrames encoder, int fps, string folder)
        {
            long interval = TimeSpan.TicksPerSecond / fps;
            long stamp = 0, nextDiskCheck = 0, frameNumber = 1, videoEnd = 0;
            bool preciseTimer = fps == 60 && timeBeginPeriod(1) == 0;
            try
            {
                while (true)
                {
                    long deadline = frameNumber * TimeSpan.TicksPerSecond / fps;
                    long now;
                    bool done, pumpOnly;
                    int generation;
                    lock (gate)
                    {
                        while (!stopping && (paused || clock.Elapsed.Ticks < deadline))
                        {
                            int wait = paused ? (audio == null ? Timeout.Infinite : 50) : Math.Max(1, (int)((deadline - clock.Elapsed.Ticks + 9999) / 10000));
                            Monitor.Wait(gate, wait);
                            if (paused && audio != null) break;
                        }
                        done = stopping; now = clock.Elapsed.Ticks; pumpOnly = paused && !done;
                        generation = pauseGeneration;
                    }
                    if (!done && !pumpOnly)
                    {
                        // Never block the UI on a screen copy. Reject even a brief pause
                        // during the copy and keep the previous frame until the next sample.
                        frame.Grab();
                        lock (gate)
                        {
                            if (stopping || generation != pauseGeneration) continue;
                        }
                    }
                    if (audio != null) audio.Pump((Mp4Writer)encoder);
                    if (pumpOnly) continue;
                    long duration = Math.Max(1, done && stamp == 0 ? Math.Max(now, interval) : now - stamp);
                    encoder.Write(frame.Image, stamp, duration);
                    videoEnd = stamp + duration;
                    if (done) break;
                    frame.Accept();
                    if (now >= nextDiskCheck)
                    {
                        nextDiskCheck = now + TimeSpan.TicksPerSecond * 5;
                        ulong free;
                        if (GetDiskFreeSpaceEx(folder, out free, IntPtr.Zero, IntPtr.Zero) && free < 32UL * 1024 * 1024)
                        { LowSpace = true; Stop(); }
                    }
                    frameNumber = Math.Max(frameNumber + 1, now * fps / TimeSpan.TicksPerSecond + 1);
                    stamp = now;
                }
            }
            finally { if (preciseTimer) timeEndPeriod(1); }
            if (audio != null)
            {
                // Give the last render-engine period time to reach loopback.
                Thread.Sleep(30);
                audio.Pump((Mp4Writer)encoder, videoEnd);
                AudioUnavailable = audio.HadDeviceError;
                AudioSilent = !audio.HasSignal;
            }
            encoder.Finish();
        }
    }
}
