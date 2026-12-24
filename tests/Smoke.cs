using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Bean
{
    sealed class Pattern : Form
    {
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Timer animate = new Timer { Interval = 50 };
        public Pattern()
        {
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Bounds = new Rectangle(work.Left + 40, work.Top + 125, 320, 192);
            ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
            animate.Tick += delegate { Invalidate(); }; animate.Start();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.Lime);
            e.Graphics.FillRectangle(Brushes.Red, 16, 16, 288, 80);
            e.Graphics.FillRectangle(Brushes.Blue, 16, 96, 288, 80);
            e.Graphics.FillRectangle(Brushes.White, 80 + (int)(clock.ElapsedMilliseconds % 1100 / 8), 70, 16, 40);
        }
        protected override void Dispose(bool disposing)
        { if (disposing) animate.Dispose(); base.Dispose(disposing); }
    }

    static class Smoke
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wparam, IntPtr lparam);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, Keys key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        static bool EscapeAvailable(IntPtr hwnd)
        {
            if (!RegisterHotKey(hwnd, 99, 0, Keys.Escape)) return false;
            UnregisterHotKey(hwnd, 99); return true;
        }
        static IntPtr Coords(Point p) { return (IntPtr)((p.Y << 16) | (p.X & 65535)); }
        static void Click(RecordBar bar, string label)
        { bar.Controls.OfType<Button>().Single(b => b.Text == label).PerformClick(); }
        // Deliver the registered shortcut message while the main window is minimized,
        // including while the picker and ready bar have their own modal message loops.
        static void CheckBackground(string folder)
        {
            string path = Path.Combine(folder, "background-prefs.txt");
            var prefs = new Preferences(path) { Folder = folder, QuickCapture = true, Audio = AudioQuality.High };
            using (var home = new Home(prefs, true))
            using (var driver = new Timer { Interval = 80 })
            {
                IntPtr handle = home.Handle;
                int step = 0;
                var wall = Stopwatch.StartNew();
                home.FormClosed += delegate { Application.ExitThread(); };
                driver.Tick += delegate
                {
                    if (wall.Elapsed.TotalSeconds > 8) throw new Exception("Background test timed out at step " + step);
                    var picker = Application.OpenForms.OfType<Picker>().FirstOrDefault(p => p.Visible);
                    if (step == 0 || step == 3)
                    {
                        if (home.Visible || picker != null || !home.HotkeyAvailable || !EscapeAvailable(handle))
                            throw new Exception("Background listener is not idle.");
                        int id = step == 0 ? 23 : 24;
                        step++; SendMessage(handle, 0x312, (IntPtr)id, IntPtr.Zero);
                    }
                    else if ((step == 1 || step == 4) && picker != null)
                    {
                        var sound = CheckAudioSwitch(picker, false, step == 1);
                        SendMessage(sound.Handle, 0xF5, IntPtr.Zero, IntPtr.Zero);
                        FormatOption(picker, "GIF").PerformClick();
                        CheckAudioSwitch(picker, true, false);
                        FormatOption(picker, "MP4").PerformClick();
                        CheckAudioSwitch(picker, false, step == 4);
                        var saved = new Preferences(path);
                        if (saved.Audio != (step == 1 ? AudioQuality.Off : AudioQuality.High) || saved.LastAudioQuality != AudioQuality.High)
                            throw new Exception("Shortcut picker lost the saved MP4 audio quality.");
                        step++; SendMessage(picker.Handle, 0x312, (IntPtr)27, IntPtr.Zero);
                    }
                    else if (step == 2 && picker == null)
                    {
                        if (home.Visible) throw new Exception("Hidden capture exposed the panel after Escape.");
                        home.BringBack();
                        CheckAudioSwitch(home, false, false);
                        var chord = Keys.Control | Keys.Alt | Keys.F8;
                        if (!home.TrySetShortcut(chord)) throw new Exception("Could not change capture shortcut.");
                        if (!RegisterHotKey(handle, 96, 0x4003, Keys.F9)) throw new Exception("Conflict fixture unavailable.");
                        try
                        {
                            if (home.TrySetShortcut(Keys.Control | Keys.Alt | Keys.F9) || !home.TrySetShortcut(chord))
                                throw new Exception("Conflicting shortcut displaced working binding.");
                        }
                        finally { UnregisterHotKey(handle, 96); }
                        if (!home.Visible) throw new Exception("Manual launch failed to reopen the panel.");
                        home.Close();
                        if (home.IsDisposed || home.Visible) throw new Exception("Closing the panel stopped the listener.");
                        step++;
                    }
                    else if (step == 5 && picker == null)
                    {
                        driver.Stop(); step++; home.Quit();
                    }
                };
                driver.Start(); Application.Run();
                if (step != 6 || !home.IsDisposed) throw new Exception("Tray quit failed.");
                Console.WriteLine("Hidden start, repeated shortcut capture, Escape, reopen, close to tray and quit passed.");
            }
        }

        static void CheckShortcutRecovery(string folder)
        {
            var prefs = new Preferences(Path.Combine(folder, "shortcut-prefs.txt")) {
                Shortcut = Keys.Control | Keys.Alt | Keys.F10, QuickCapture = false
            };
            using (var owner = new Form())
            using (var home = new Home(prefs, true))
            {
                if (!RegisterHotKey(owner.Handle, 98, 0x4003, Keys.F10)) throw new Exception("Could not reserve test shortcut.");
                var record = home.Controls.OfType<Button>().Single(b => b.Text == "Record");
                try
                {
                    home.BringBack();
                    if (!record.AccessibleName.Contains("Ctrl+Alt+F10 is in use"))
                        throw new Exception("Shortcut conflict was not displayed.");
                    home.Close();
                }
                finally { UnregisterHotKey(owner.Handle, 98); }
                var wait = Stopwatch.StartNew();
                while (record.AccessibleName.Contains("in use") && wait.Elapsed.TotalSeconds < 5)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(20);
                }
                if (home.Visible || record.AccessibleName.Contains("in use") || RegisterHotKey(owner.Handle, 98, 0x4003, Keys.F10))
                    throw new Exception("The background listener did not reclaim its shortcut.");
                home.Quit();
            }
            Console.WriteLine("Shortcut conflict indication and automatic recovery passed.");
        }

        static void CheckLauncher(string folder, Rectangle region)
        {
            var prefs = new Preferences(Path.Combine(folder, "launcher-prefs.txt")) { Folder = folder, QuickCapture = false, OpenFolderAfterSave = false, CountdownSeconds = 7, Audio = AudioQuality.High };
            using (var home = new Home(prefs, false, delegate { throw new Exception("Opened a folder despite opt-out."); }))
            using (var driver = new Timer { Interval = 100 })
            {
                int step = -3, count = Directory.GetFiles(folder, "Bean *").Length;
                var wall = Stopwatch.StartNew();
                driver.Tick += delegate
                {
                    if (wall.Elapsed.TotalSeconds > 12) throw new Exception("Launcher test timed out at step " + step);
                    var picker = Application.OpenForms.OfType<Picker>().FirstOrDefault();
                    var bar = Application.OpenForms.OfType<RecordBar>().FirstOrDefault();
                    if (step == -3 && home.Visible)
                    {
                        if (!home.TopMost || !EscapeAvailable(home.Handle)) throw new Exception("Idle panel or Escape ownership is wrong.");
                        var toggle = home.Controls.OfType<CountdownSwitch>().Single();
                        if (!toggle.Visible || !toggle.Checked || !toggle.Text.Contains("7 s")) throw new Exception("Main countdown switch is missing its delay.");
                        SendMessage(toggle.Handle, 0xF5, IntPtr.Zero, IntPtr.Zero); // BM_CLICK
                        var restored = new Preferences(Path.Combine(folder, "launcher-prefs.txt"));
                        var sound = home.Controls.OfType<CheckBox>().Single(b => b.AccessibleName == "Record system audio");
                        if (!sound.Checked || !sound.Enabled) throw new Exception("MP4 audio switch should be on.");
                        SendMessage(sound.Handle, 0xF5, IntPtr.Zero, IntPtr.Zero);
                        var muted = new Preferences(Path.Combine(folder, "launcher-prefs.txt"));
                        if (muted.Audio != AudioQuality.Off || muted.LastAudioQuality != AudioQuality.High || sound.Text != "Muted")
                            throw new Exception("Muting failed to preserve audio quality.");
                        FormatOption(home, "GIF").PerformClick();
                        if (sound.Enabled || sound.Checked || sound.Text != "GIF is silent") throw new Exception("GIF audio switch is incorrect.");
                        FormatOption(home, "MP4").PerformClick();
                        if (!sound.Enabled || sound.Checked) throw new Exception("Format change lost mute.");
                        SendMessage(sound.Handle, 0xF5, IntPtr.Zero, IntPtr.Zero);
                        if (prefs.Audio != AudioQuality.High || !sound.Checked) throw new Exception("Unmute did not restore high quality.");
                        SendMessage(sound.Handle, 0xF5, IntPtr.Zero, IntPtr.Zero);
                        if (restored.CountdownSeconds != 0 || restored.CountdownDelay != 7) throw new Exception("Countdown switch lost the preferred delay.");
                        step++;
                        home.Controls.OfType<Button>().Single(b => b.Text == "Record").PerformClick();
                    }
                    else if (step == -2 && picker != null && picker.Visible)
                    {
                        var toggle = picker.Controls.OfType<Panel>().Single().Controls.OfType<CountdownSwitch>().Single();
                        if (toggle.Checked) throw new Exception("Picker ignored the main countdown switch.");
                        SendMessage(toggle.Handle, 0xF5, IntPtr.Zero, IntPtr.Zero);
                        if (prefs.CountdownSeconds != 7) throw new Exception("Picker failed to restore the delay.");
                        Point a = picker.PointToClient(region.Location);
                        SendMessage(picker.Handle, 0x201, (IntPtr)1, Coords(a));
                        SendMessage(picker.Handle, 0x200, (IntPtr)1, Coords(new Point(a.X + 40, a.Y + 30)));
                        if (!picker.Capture || EscapeAvailable(home.Handle)) throw new Exception("Marquee did not own Escape during drag.");
                        step++; SendMessage(picker.Handle, 0x312, (IntPtr)27, IntPtr.Zero);
                    }
                    else if (step == -1 && home.Visible && picker == null)
                    {
                        if (!home.TopMost || !EscapeAvailable(home.Handle) || Directory.GetFiles(folder, "Bean *").Length != count)
                            throw new Exception("Escape during drag failed to return to idle.");
                        var toggle = home.Controls.OfType<CountdownSwitch>().Single();
                        if (!toggle.Checked) throw new Exception("Panel did not reflect the picker change.");
                        SendMessage(toggle.Handle, 0xF5, IntPtr.Zero, IntPtr.Zero);
                        step++;
                    }
                    else if (step == 0 && home.Visible)
                    {
                        if (picker != null || bar != null) throw new Exception("Launch must be idle.");
                        if (!home.HotkeyAvailable) throw new Exception("Capture shortcut registration failed.");
                        home.WindowState = FormWindowState.Minimized; step++;
                        SendMessage(home.Handle, 0x312, (IntPtr)23, IntPtr.Zero);
                    }
                    else if ((step == 1 || step == 4) && picker != null && picker.Visible)
                    {
                        step++; picker.SelectArea(region);
                    }
                    else if (step == 2 && bar != null && bar.Visible)
                    {
                        if (EscapeAvailable(home.Handle)) throw new Exception("Prepared area did not own Escape.");
                        FormatOption(bar, "GIF").PerformClick();
                        CheckAudioSwitch(bar, true, false);
                        FormatOption(bar, "MP4").PerformClick();
                        var sound = CheckAudioSwitch(bar, false, false);
                        SendMessage(sound.Handle, 0xF5, IntPtr.Zero, IntPtr.Zero);
                        if (new Preferences(Path.Combine(folder, "launcher-prefs.txt")).Audio != AudioQuality.High)
                            throw new Exception("Ready bar did not restore the saved MP4 audio quality.");
                        step++; SendMessage(bar.Handle, 0x312, (IntPtr)27, IntPtr.Zero);
                    }
                    else if (step == 3 && home.Visible && bar == null)
                    {
                        if (!home.TopMost || !EscapeAvailable(home.Handle) || Application.OpenForms.OfType<Outline>().Any(f => f.Visible) ||
                            Directory.GetFiles(folder, "Bean *").Length != count) throw new Exception("Escape failed to clear the prepared area.");
                        CheckAudioSwitch(home, false, true);
                        step++; SendMessage(home.Handle, 0x312, (IntPtr)23, IntPtr.Zero);
                    }
                    else if (step == 5 && bar != null && bar.Visible)
                    {
                        var sound = CheckAudioSwitch(bar, false, true);
                        SendMessage(sound.Handle, 0xF5, IntPtr.Zero, IntPtr.Zero);
                        if (prefs.Audio != AudioQuality.Off) throw new Exception("Ready bar did not mute the next recording.");
                        step++; SendMessage(home.Handle, 0x312, (IntPtr)23, IntPtr.Zero);
                        if (bar.Text != "Bean recording") throw new Exception("Countdown was not skipped.");
                    }
                    else if (step == 6 && bar != null && bar.Duration.TotalSeconds > 0.5)
                    {
                        if (home.Visible || !EscapeAvailable(home.Handle)) throw new Exception("Recording did not release Escape or hide the idle panel.");
                        step++; Click(bar, "✓  Finish");
                    }
                    else if (step == 7 && home.Visible && bar == null)
                    {
                        if (Directory.GetFiles(folder, "Bean *.mp4").Length == 0 ||
                            !home.Controls.OfType<Button>().Any(b => b.Visible && b.Text == "Play last clip"))
                            throw new Exception("Saved clip did not return to launcher.");
                        driver.Stop(); step++; home.Quit();
                    }
                };
                driver.Start(); Application.Run(home);
                if (step != 8) throw new Exception("Launcher closed early.");
                Console.WriteLine("Floating panel, Escape during drag and after selection, restart, recording, and return after saving passed.");
            }
        }
        static void CheckGifColours(string folder)
        {
            var size = new Size(192, 96);
            using (var source = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                // A warm gradient, shadows and a patch of flat off-grid UI colours.
                for (int y = 0; y < size.Height; y++)
                    for (int x = 0; x < size.Width; x++)
                        source.SetPixel(x, y, Color.FromArgb(55 + x * 173 / 191, 35 + x * 93 / 191 + y / 3, 62 + y * 77 / 95));
                source.Save(Path.Combine(folder, "colour-reference.png"));
                foreach (int colors in new int[] { 64, 128, 256 })
                    foreach (bool dither in new bool[] { false, true })
                    {
                        string path = Path.Combine(folder, "colour-" + colors + (dither ? "-smooth" : "-plain") + ".gif");
                        using (var frame = source.Clone(new Rectangle(Point.Empty, size), source.PixelFormat))
                        using (var writer = new GifWriter(path, size, colors, dither))
                        {
                            writer.Write(frame, 0, 1000000);
                            frame.SetPixel(1, 1, Color.FromArgb(41, 137, 193));
                            frame.SetPixel(190, 94, Color.FromArgb(233, 155, 117));
                            writer.Write(frame, 1000000, 1000000);
                            writer.Write(frame, 2000000, 1000000);
                            using (var g = Graphics.FromImage(frame)) g.Clear(Color.FromArgb(84, 61, 159));
                            writer.Write(frame, 3000000, 1000000);
                            writer.Finish();
                        }
                        using (var decoded = new Bitmap(path))
                        {
                            long error = 0;
                            for (int y = 0; y < size.Height; y++)
                                for (int x = 0; x < size.Width; x++)
                                {
                                    var a = source.GetPixel(x, y); var b = decoded.GetPixel(x, y);
                                    error += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
                                }
                            double mae = error / (double)(size.Width * size.Height * 3);
                            if (mae >= 9) throw new Exception("Adaptive palette colour error: " + mae);
                            decoded.SelectActiveFrame(System.Drawing.Imaging.FrameDimension.Time, 1);
                            if (decoded.GetPixel(1, 1).ToArgb() != Color.FromArgb(41, 137, 193).ToArgb() ||
                                decoded.GetPixel(190, 94).ToArgb() != Color.FromArgb(233, 155, 117).ToArgb())
                                throw new Exception("Local palette lost an exact artwork colour.");
                            Console.WriteLine(Path.GetFileName(path) + ": mean channel error " + mae.ToString("0.00"));
                        }
                    }
            }
        }
        static void CheckGifGradient()
        {
            var size = new Size(95, 39);
            using (var ramp = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                for (int y = 0; y < size.Height; y++)
                    for (int x = 0; x < size.Width; x++)
                    {
                        int v = x + y;
                        ramp.SetPixel(x, y, x == 65 ? Color.White : Color.FromArgb(v, v + 1, v + 2));
                    }
                var output = new int[size.Width * size.Height];
                var bits = ramp.LockBits(new Rectangle(Point.Empty, size), System.Drawing.Imaging.ImageLockMode.ReadOnly, ramp.PixelFormat);
                try { GifSmoothing.Copy(bits.Scan0, bits.Stride, size, output, 40); }
                finally { ramp.UnlockBits(bits); }
                for (int y = 1; y < size.Height - 1; y++)
                    for (int x = 1; x < size.Width - 1; x++)
                    {
                        int expected = ramp.GetPixel(x, y).ToArgb() & 0xffffff;
                        if (output[y * size.Width + x] != expected)
                            throw new Exception("Smoothing introduced a step in the gradient or softened its one-pixel line.");
                    }
            }
        }

        static void CheckGifOptimization(string folder)
        {
            var size = new Size(257, 129);
            var random = new Random(209);
            using (var frame = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                // An exact 256-colour image exercises dictionary growth, clearing and odd frame dimensions.
                for (int y = 0; y < size.Height; y++)
                    for (int x = 0; x < size.Width; x++)
                    {
                        int v = random.Next(256);
                        frame.SetPixel(x, y, Color.FromArgb(v, v, v));
                    }
                foreach (GifOptimization level in Enum.GetValues(typeof(GifOptimization)))
                {
                    string path = Path.Combine(folder, "opt-" + level + ".gif");
                    using (var input = frame.Clone(new Rectangle(Point.Empty, size), frame.PixelFormat))
                    using (var writer = new GifWriter(path, size, 256, true, level))
                    {
                        writer.Write(input, 0, 1000000);
                        input.SetPixel(0, 0, Color.Red); input.SetPixel(256, 128, Color.Lime);
                        writer.Write(input, 1000000, 1000000);
                        writer.Write(input, 2000000, 1000000);
                        writer.Finish();
                    }
                    using (var gif = new Bitmap(path))
                    {
                        if (gif.GetFrameCount(System.Drawing.Imaging.FrameDimension.Time) != 2)
                            throw new Exception("Identical frames were not merged at " + level);
                        var delays = gif.GetPropertyItem(0x5100).Value;
                        if (BitConverter.ToInt32(delays, 0) != 10 || BitConverter.ToInt32(delays, 4) != 20)
                            throw new Exception("Incorrect GIF timing at " + level);
                        if (level == GifOptimization.FullDetail)
                            for (int y = 0; y < size.Height; y++)
                                for (int x = 0; x < size.Width; x++)
                                    if (gif.GetPixel(x, y) != frame.GetPixel(x, y)) throw new Exception("LZW round trip failed");
                        Color center = gif.GetPixel(128, 64);
                        gif.SelectActiveFrame(System.Drawing.Imaging.FrameDimension.Time, 1);
                        if (gif.GetPixel(128, 64) != center || gif.GetPixel(0, 0).ToArgb() != Color.Red.ToArgb() ||
                            gif.GetPixel(256, 128).ToArgb() != Color.Lime.ToArgb()) throw new Exception("Incorrect GIF patch at " + level);
                    }
                }
            }
        }

        static void CheckGifBackground(string folder)
        {
            string path = Path.Combine(folder, "clustered.gif");
            using (var frame = new Bitmap(160, 96, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            using (var writer = new GifWriter(path, frame.Size, 128, true, GifOptimization.Balanced))
            {
                for (int y = 0; y < frame.Height; y++)
                    for (int x = 0; x < frame.Width; x++)
                        frame.SetPixel(x, y, Color.FromArgb(x, 70 + y, 128));
                writer.Write(frame, 0, 1000000);
                using (var g = Graphics.FromImage(frame))
                {
                    g.FillRectangle(Brushes.Red, 0, 0, 32, 96);
                    g.FillRectangle(Brushes.Lime, 128, 0, 32, 96);
                }
                writer.Write(frame, 1000000, 1000000);
                writer.Finish();
            }
            using (var gif = new Bitmap(path))
            using (var background = gif.Clone(new Rectangle(32, 0, 96, 96), System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                gif.SelectActiveFrame(System.Drawing.Imaging.FrameDimension.Time, 1);
                if (gif.GetPixel(0, 0).ToArgb() != Color.Red.ToArgb() || gif.GetPixel(159, 95).ToArgb() != Color.Lime.ToArgb())
                    throw new Exception("Clustered GIF update lost a changed area.");
                for (int y = 0; y < background.Height; y++)
                    for (int x = 0; x < background.Width; x++)
                        if (gif.GetPixel(32 + x, y).ToArgb() != background.GetPixel(x, y).ToArgb())
                            throw new Exception("Static background flickered between moving regions.");
            }
        }

        static void CheckGifHolds(string folder)
        {
            string path = Path.Combine(folder, "long-hold.gif");
            using (var frame = new Bitmap(64, 32, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            using (var writer = new GifWriter(path, frame.Size))
            {
                writer.Write(frame, 0, 1000000);
                writer.Write(frame, 1000000, 6553000000L);
                writer.Write(frame, 6554000000L, 1000000);
                frame.SetPixel(5, 6, Color.Lime);
                writer.Write(frame, 6555000000L, 1000000);
                writer.Write(frame, 6556000000L, 1000000);
                writer.Finish();
            }
            using (var gif = new Bitmap(path))
            {
                var delays = gif.GetPropertyItem(0x5100).Value;
                if (delays.Length != 12 || BitConverter.ToInt32(delays, 0) != 65535 ||
                    BitConverter.ToInt32(delays, 4) != 15 || BitConverter.ToInt32(delays, 8) != 20)
                    throw new Exception("Long GIF hold overflow or final delay was lost.");
                gif.SelectActiveFrame(System.Drawing.Imaging.FrameDimension.Time, 2);
                if (gif.GetPixel(5, 6).ToArgb() != Color.Lime.ToArgb()) throw new Exception("GIF update failed after long hold.");
            }
        }

        static void CheckStopBeforeCapture(string folder, Rectangle region)
        {
            foreach (bool gif in new bool[] { false, true })
            {
                var recording = new Recording();
                recording.Pause(true);
                var task = recording.Start(region, gif, folder, Quality.Small, false, 128, true, GifOptimization.Strong, AudioQuality.Off);
                string output = recording.FinalPath;
                recording.Stop();
                if (!task.Wait(5000) || recording.FinalPath != null || File.Exists(output) || File.Exists(recording.PartialPath))
                    throw new Exception("Stopping before the first frame left a recording behind.");
            }
            Console.WriteLine("Stopping before the first MP4 or GIF frame passed.");
        }

        static void CheckMotionCut(string folder)
        {
            var size = new Size(1280, 720);
            var random = new Random(731);
            var preset = EncodingPreset.For(Quality.Balanced);
            using (var frame = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            using (var g = Graphics.FromImage(frame))
            using (var writer = new Mp4Writer(Path.Combine(folder, "motion-cut.mp4"), size, 20, preset))
            {
                for (int i = 0; i < 60; i++)
                {
                    if (i < 40)
                    {
                        g.Clear(Color.DarkBlue);
                        for (int j = 0; j < 4500; j++)
                        {
                            int x = random.Next(size.Width), y = random.Next(size.Height);
                            g.DrawLine(j % 2 == 0 ? Pens.SkyBlue : Pens.White, x, y, x + 15, y - 7);
                        }
                    }
                    else if (i == 40)
                    {
                        using (var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(
                            new Rectangle(Point.Empty, size), Color.MidnightBlue, Color.SlateGray, 35f))
                            g.FillRectangle(gradient, new Rectangle(Point.Empty, size));
                        g.FillEllipse(Brushes.LightSteelBlue, 380, 120, 510, 505);
                        for (int x = 420; x < 850; x += 6) g.DrawLine(Pens.MidnightBlue, x, 110, x - 45, 320);
                        g.Flush();
                        frame.Save(Path.Combine(folder, "motion-cut-reference.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    writer.Write(frame, i * 500000L, 500000L);
                }
                writer.Finish();
            }
        }

        static void CheckPlaybackClock()
        {
            // Replay a virtual device whose QPC timestamps trail the desktop by
            // roughly 51 hours. Vary poll latency across 60,000 ten-ms packets.
            const long wall = 288668L * LoopbackCapture.Rate;
            const long origin = 104201L * LoopbackCapture.Rate;
            const int count = 480;
            var clock = new PlaybackClock();
            for (int i = 0; i < 60000; i++)
            {
                long offset = i * count;
                int flags = i == 0 ? 1 : i % 77 == 0 ? 4 : 0;
                long stamp = i < 30000 ? origin + offset : wall + offset;
                long start = clock.Map(stamp, offset, count, flags, wall + offset + i % 5 * 147);
                if (start != wall + offset) throw new Exception("Virtual audio packets lost their spacing.");
            }
            long afterGap = wall + 60000 * count + LoopbackCapture.Rate;
            if (clock.Map(0, 0, count, 5, afterGap) != afterGap)
                throw new Exception("Playback ignored an actual discontinuity.");
            var normal = new PlaybackClock();
            if (normal.Map(wall, 0, count, 0, wall + 680) != wall ||
                normal.Map(wall + 481, count, count, 0, wall + 1190) != wall + count)
                throw new Exception("A normal device lost its audio timestamps.");
            Console.WriteLine("Virtual device clock offset, jitter, reset and gaps passed.");
        }

        static void CheckDisconnectedOutput(string folder)
        {
            const string id = "{0.0.0.00000000}.{00000000-0000-0000-0000-000000000000}";
            const string name = "Offline test headphones";
            string path = Path.Combine(folder, "offline-output.txt");
            new Preferences(path) { AudioDeviceId = id, AudioDeviceName = name }.Save();
            foreach (bool restoreDefault in new bool[] { false, true })
            {
                using (var settings = new Settings(new Preferences(path)))
                {
                    settings.Shown += delegate
                    {
                        var output = FindByName<ComboBox>(settings, "Playback device");
                        if (output.SelectedIndex <= 0 || !output.Text.Contains(name))
                            throw new Exception("A disconnected output disappeared from MP4 settings.");
                        if (restoreDefault) output.SelectedIndex = 0;
                        settings.Controls.OfType<Button>().Single(b => b.Text == "Save").PerformClick();
                    };
                    if (settings.ShowDialog() != DialogResult.OK) throw new Exception("Saving the offline output failed.");
                }
                var saved = new Preferences(path);
                if (saved.AudioDeviceId != (restoreDefault ? "" : id) || saved.AudioDeviceName != (restoreDefault ? "" : name))
                    throw new Exception("The disconnected output should persist until Windows default is chosen.");
            }
        }

        static void CheckOptions(string folder)
        {
            string path = Path.Combine(folder, "preferences.txt");
            File.WriteAllLines(path, new string[] { "gif", folder });
            var prefs = new Preferences(path);
            if (prefs.CountdownSeconds != 3 || !prefs.CountdownSound || !prefs.OpenFolderAfterSave || prefs.Shortcut != CaptureShortcut.Default || prefs.Audio != AudioQuality.Compact || prefs.Optimization != GifOptimization.Balanced || prefs.GifColors != 256 || !prefs.GifDither || prefs.Video60Fps || !prefs.QuickCapture || !prefs.Gif || prefs.Folder != folder || prefs.VideoQuality != Quality.Balanced)
                throw new Exception("Legacy preferences failed to load.");
            if (prefs.AudioDeviceId != "" || prefs.AudioDeviceName != "")
                throw new Exception("Legacy audio should use the Windows default.");
            string selectedOutput = null;
            using (var settings = new Settings(prefs))
            {
                settings.Shown += delegate
                {
                    settings.BeginInvoke((Action)delegate
                    {
                        var tabs = settings.Controls.OfType<TabControl>().Single();
                        var mp4 = tabs.TabPages[0]; var gif = tabs.TabPages[1]; var general = tabs.TabPages[2];
                        if (tabs.SelectedTab != gif || mp4.Text != "MP4" || gif.Text != "GIF" || general.Text != "General")
                            throw new Exception("Settings did not open on the active GIF format.");
                        var gifChoices = gif.Controls.OfType<ComboBox>();
                        gifChoices.Single(b => b.AccessibleName == "GIF colours").SelectedItem = 128;
                        gifChoices.Single(b => b.AccessibleName == "GIF optimization").SelectedIndex = (int)GifOptimization.Strong;
                        gifChoices.Single(b => b.AccessibleName == "GIF quality").SelectedIndex = (int)Quality.Small;
                        gif.Controls.OfType<CheckBox>().Single().Checked = false;
                        tabs.SelectedTab = general;
                        general.Controls.OfType<NumericUpDown>().Single().Value = 8;
                        general.Controls.OfType<CheckBox>().Single(b => b.Text == "Play countdown ticks").Checked = false;
                        general.Controls.OfType<CheckBox>().Single(b => b.Text == "Quick capture on open").Checked = false;
                        general.Controls.OfType<CheckBox>().Single(b => b.Text == "Open folder after saving a recording").Checked = false;
                        general.Controls.OfType<TextBox>().Single(b => b.AccessibleName == "Recording folder").Text = Path.Combine(folder, "Saved clips");
                        general.Controls.OfType<ComboBox>().Single(b => b.AccessibleName == "Shortcut modifiers").SelectedItem = Keys.Control | Keys.Shift;
                        general.Controls.OfType<ComboBox>().Single(b => b.AccessibleName == "Shortcut key").SelectedItem = Keys.F8;
                        tabs.SelectedTab = mp4;
                        var videoChoices = mp4.Controls.OfType<ComboBox>();
                        videoChoices.Single(b => b.AccessibleName == "MP4 audio").SelectedIndex = (int)AudioQuality.High;
                        videoChoices.Single(b => b.AccessibleName == "MP4 quality").SelectedIndex = (int)Quality.High;
                        var output = videoChoices.Single(b => b.AccessibleName == "Playback device");
                        if (output.SelectedIndex != 0) throw new Exception("Expected the Windows default playback device.");
                        if (output.Items.Count > 1)
                        {
                            output.SelectedIndex = 1;
                            selectedOutput = output.Text;
                        }
                        mp4.Controls.OfType<CheckBox>().Single().Checked = true;
                        settings.Controls.OfType<Button>().Single(b => b.Text == "Save").PerformClick();
                    });
                };
                if (settings.ShowDialog() != DialogResult.OK) throw new Exception("Settings failed to save.");
            }
            if (selectedOutput != null && (String.IsNullOrEmpty(prefs.AudioDeviceId) ||
                String.IsNullOrEmpty(prefs.AudioDeviceName) || !selectedOutput.Contains(prefs.AudioDeviceName)))
                throw new Exception("The chosen playback device was not saved.");
            string savedId = prefs.AudioDeviceId, savedName = prefs.AudioDeviceName;
            prefs.Gif = false; // Select MP4 for this in-memory opening only.
            using (var settings = new Settings(prefs))
            {
                settings.Shown += delegate
                {
                    var tabs = settings.Controls.OfType<TabControl>().Single();
                    if (tabs.SelectedTab.Text != "MP4") throw new Exception("Expected the MP4 settings tab.");
                    var output = tabs.SelectedTab.Controls.OfType<ComboBox>().Single(b => b.AccessibleName == "Playback device");
                    if (selectedOutput != null && (output.SelectedIndex <= 0 || !output.Text.Contains(savedName)))
                        throw new Exception("MP4 settings did not reopen on the saved device.");
                    output.SelectedIndex = 0;
                    tabs.SelectedTab.Controls.OfType<CheckBox>().Single().Checked = false;
                    tabs.SelectedIndex = 1;
                    tabs.SelectedTab.Controls.OfType<CheckBox>().Single().Checked = true;
                    tabs.SelectedIndex = 2;
                    tabs.SelectedTab.Controls.OfType<NumericUpDown>().Single().Value = 0;
                    tabs.SelectedTab.Controls.OfType<TextBox>().Single().Text = folder;
                    tabs.SelectedTab.Controls.OfType<CheckBox>().Single(b => b.Text == "Open folder after saving a recording").Checked = true;
                    settings.Controls.OfType<Button>().Single(b => b.Text == "Cancel").PerformClick();
                };
                settings.ShowDialog();
                if (prefs.CountdownSeconds != 8 || prefs.OpenFolderAfterSave || prefs.Folder != Path.Combine(folder, "Saved clips") || prefs.Gif || !prefs.Video60Fps || prefs.GifDither) throw new Exception("Cancel applied pending tab edits.");
            }
            var restored = new Preferences(path);
            if (prefs.AudioDeviceId != savedId || prefs.AudioDeviceName != savedName ||
                restored.AudioDeviceId != savedId || restored.AudioDeviceName != savedName)
                throw new Exception("Saving or cancelling changed the selected playback device.");
            CheckDisconnectedOutput(folder);
            if (restored.CountdownSeconds != 8 || restored.CountdownSound || restored.Shortcut != (Keys.Control | Keys.Shift | Keys.F8) || restored.Audio != AudioQuality.High || restored.Optimization != GifOptimization.Strong || restored.GifColors != 128 || restored.GifDither || !restored.Video60Fps || restored.QuickCapture || restored.VideoQuality != Quality.High || restored.GifQuality != Quality.Small ||
                !restored.Gif || restored.OpenFolderAfterSave || restored.Folder != Path.Combine(folder, "Saved clips")) throw new Exception("Settings failed to round trip.");
            foreach (Quality quality in Enum.GetValues(typeof(Quality)))
            {
                var preset = EncodingPreset.For(quality);
                foreach (bool gif in new bool[] { false, true })
                {
                    Size size = Recording.OutputSize(new Size(1920, 1080), gif, preset);
                    string sample = Path.Combine(folder, "preset-" + quality + (gif ? ".gif" : ".mp4"));
                    int fps = gif ? preset.GifFps : preset.VideoFps;
                    using (var bitmap = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                    using (var g = Graphics.FromImage(bitmap))
                    using (var encoder = gif ? (IFrames)new GifWriter(sample, size) : new Mp4Writer(sample, size, fps, preset))
                    {
                        for (int f = 0; f < fps; f++)
                        {
                            g.Clear(f % 2 == 0 ? Color.Blue : Color.Green);
                            encoder.Write(bitmap, f * TimeSpan.TicksPerSecond / fps, TimeSpan.TicksPerSecond / fps);
                        }
                        encoder.Finish();
                    }
                }
            }
        }
        static CheckBox CheckAudioSwitch(Control parent, bool gif, bool on)
        {
            var sound = FindByName<CheckBox>(parent, "Record system audio");
            if (sound == null || !sound.Visible || sound.Enabled == gif || sound.Checked != on ||
                sound.Text != (gif ? "GIF is silent" : on ? "Sound on" : "Muted"))
                throw new Exception("Unexpected audio control state on " + parent.Text);
            return sound;
        }
        static RadioButton FormatOption(Control parent, string name)
        { return FindByName<RadioButton>(parent, name); }
        static T FindByName<T>(Control parent, string name) where T : Control
        {
            if (parent is T && parent.AccessibleName == name) return (T)parent;
            foreach (Control child in parent.Controls)
            {
                var found = FindByName<T>(child, name);
                if (found != null) return found;
            }
            return null;
        }
        static void CheckCountdown(string folder, Rectangle region)
        {
            var prefs = new Preferences(Path.Combine(folder, "timer-prefs.txt")) {
                Folder = Path.Combine(folder, "countdown clips"), QuickCapture = true, CountdownSeconds = 2, Gif = true
            };
            foreach (bool cancel in new bool[] { true, false })
            using (var bar = new RecordBar(region, prefs))
            using (var driver = new Timer { Interval = 60 })
            {
                var wall = new Stopwatch();
                bool sawCountdown = false;
                bar.Shown += delegate { wall.Start(); };
                driver.Tick += delegate
                {
                    if (wall.Elapsed.TotalSeconds > 8) throw new Exception("Countdown timed out.");
                    if (wall.Elapsed.TotalMilliseconds < 1400)
                    {
                        if (Directory.Exists(prefs.Folder) || bar.Duration != TimeSpan.Zero || bar.Text != "Bean • Countdown")
                            throw new Exception("Capture began during the countdown.");
                        sawCountdown = true;
                        bar.StartWhenReady(); // Repeated shortcut must not skip or reset the timer.
                        if (cancel) SendMessage(bar.Handle, 0x312, (IntPtr)27, IntPtr.Zero);
                    }
                    else if (bar.Duration.TotalMilliseconds >= 350)
                    {
                        if (wall.Elapsed.TotalSeconds < 2) throw new Exception("Countdown ended early.");
                        Click(bar, "✓  Finish");
                    }
                };
                driver.Start(); bar.ShowDialog(); driver.Stop();
                if (!sawCountdown || (cancel ? bar.Saved != null || Directory.Exists(prefs.Folder) : !File.Exists(bar.Saved)))
                    throw new Exception("Countdown capture outcome was incorrect.");
            }
            Console.WriteLine("Timed GIF start, duplicate shortcut, and Escape without creating a file passed.");
        }
        static void CheckQuickCapture(string folder, Rectangle region)
        {
            var prefs = new Preferences(Path.Combine(folder, "new-user.txt")) { Folder = folder };
            int opened = 0;
            using (var home = new Home(prefs, false, delegate(string destination)
            {
                if (destination != folder || Directory.GetFiles(destination, "Bean *.gif").Length == 0)
                    throw new Exception("Opened an incorrect folder or opened before saving.");
                opened++;
            }))
            using (var driver = new Timer { Interval = 100 })
            {
                int step = 0, count = Directory.GetFiles(folder, "Bean *").Length;
                var wall = Stopwatch.StartNew();
                driver.Tick += delegate
                {
                    if (wall.Elapsed.TotalSeconds > 12) throw new Exception("Quick capture timed out at step " + step);
                    var picker = Application.OpenForms.OfType<Picker>().FirstOrDefault();
                    var bar = Application.OpenForms.OfType<RecordBar>().FirstOrDefault();
                    if (step == 0 && picker != null && picker.Visible)
                    {
                        FormatOption(picker, "GIF").PerformClick();
                        step++; SendMessage(picker.Handle, 0x312, (IntPtr)27, IntPtr.Zero);
                    }
                    else if (step == 1 && home.Visible && picker == null)
                    {
                        if (Directory.GetFiles(folder, "Bean *").Length != count) throw new Exception("Escape created a file.");
                        if (!FormatOption(home, "GIF").Checked || !FormatOption(home, "GIF").Text.Contains("✓"))
                            throw new Exception("Panel did not show the selected GIF.");
                        FormatOption(home, "MP4").PerformClick();
                        if (new Preferences(Path.Combine(folder, "new-user.txt")).Gif) throw new Exception("MP4 selection was not saved.");
                        step++; home.BringBack();
                        SendMessage(home.Handle, 0x312, (IntPtr)23, IntPtr.Zero);
                    }
                    else if (step == 2 && picker != null && picker.Visible)
                    {
                        if (!FormatOption(picker, "MP4").Checked) throw new Exception("Picker did not use the panel selection.");
                        FormatOption(picker, "GIF").PerformClick();
                        Point a = picker.PointToClient(region.Location), b = new Point(a.X + region.Width, a.Y + region.Height);
                        step++;
                        SendMessage(picker.Handle, 0x201, (IntPtr)1, Coords(a));
                        SendMessage(picker.Handle, 0x202, IntPtr.Zero, Coords(b));
                    }
                    else if (step == 3 && bar != null && bar.Duration.TotalSeconds > 0.5)
                    {
                        if (EscapeAvailable(home.Handle)) throw new Exception("Quick recording does not own Esc.");
                        step++; SendMessage(bar.Handle, 0x312, (IntPtr)27, IntPtr.Zero);
                    }
                    else if (step == 4 && home.Visible && bar == null)
                    {
                        if (Directory.GetFiles(folder, "Bean *.gif").Length != count + 1 || !EscapeAvailable(home.Handle))
                            throw new Exception("Escape failed to save quick capture.");
                        driver.Stop(); step++; home.Quit();
                    }
                };
                driver.Start(); Application.Run(home);
                if (step != 5 || opened != 1) throw new Exception("Quick capture must open the folder exactly once after saving.");
                Console.WriteLine("Quick capture on launch, cancel, reopen, start on release, and Escape to save passed.");
            }
        }
        static MemoryStream Tone(int hz)
        {
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            const int rate = 48000, bytes = rate * 2;
            w.Write(0x46464952); w.Write(36 + bytes); w.Write(0x45564157); w.Write(0x20746d66);
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(bytes);
            w.Write((short)2); w.Write((short)16); w.Write(0x61746164); w.Write(bytes);
            // A unique waveform lets the verifier locate short sections even on an otherwise quiet device.
            uint state = 0; int sign = 1;
            for (int i = 0; i < rate; i++)
            {
                int pos = i;
                if (pos == 0) state = (uint)hz;
                if (pos % 80 == 0)
                {
                    state = unchecked(state * 1664525u + 1013904223u);
                    sign = (state >> 31) == 0 ? -1 : 1;
                }
                double envelope = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (pos % 80) / 80);
                w.Write((short)(1400 * sign * envelope * Math.Sin(2 * Math.PI * hz * pos / rate)));
            }
            stream.Position = 0; return stream;
        }

        static void WaitForStart(Recording recording, System.Threading.Tasks.Task task)
        {
            var timeout = Stopwatch.StartNew();
            while (recording.Elapsed.Ticks == 0 && !task.IsCompleted && timeout.Elapsed.TotalSeconds < 5)
                System.Threading.Thread.Sleep(10);
            if (task.IsCompleted) task.GetAwaiter().GetResult();
            if (recording.Elapsed.Ticks == 0) throw new Exception("Audio capture failed to start");
        }

        static void CheckAudio(string folder, Rectangle region)
        {
            using (var before = Tone(2216))
            using (var paused = Tone(3216))
            using (var after = Tone(4216))
            using (var first = new System.Media.SoundPlayer(before))
            using (var middle = new System.Media.SoundPlayer(paused))
            using (var last = new System.Media.SoundPlayer(after))
            {
                foreach (AudioQuality quality in Enum.GetValues(typeof(AudioQuality)))
                {
                    var reference = new Recording();
                    var referenceTask = reference.Start(region, false, folder, Quality.Small, false, 256, true, GifOptimization.Balanced, AudioQuality.High);
                    var rec = new Recording();
                    WaitForStart(reference, referenceTask);
                    var task = rec.Start(region, false, folder, Quality.Small, false, 256, true, GifOptimization.Balanced, quality);
                    try
                    {
                        WaitForStart(rec, task);
                        double start = (reference.Elapsed - rec.Elapsed).TotalSeconds;
                        first.PlayLooping(); System.Threading.Thread.Sleep(850);
                        rec.Pause(true);
                        double cut = rec.Elapsed.TotalSeconds, pauseStart = reference.Elapsed.TotalSeconds;
                        middle.PlayLooping(); System.Threading.Thread.Sleep(700);
                        middle.Stop(); System.Threading.Thread.Sleep(120);
                        double gap = reference.Elapsed.TotalSeconds - pauseStart;
                        rec.Pause(false); last.PlayLooping(); System.Threading.Thread.Sleep(850);
                        File.WriteAllText(Path.Combine(folder, "sync-" + quality + ".txt"),
                            string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:R} {1:R} {2:R}", start, cut, gap));
                    }
                    finally
                    {
                        rec.Stop(); last.Stop();
                        try { task.GetAwaiter().GetResult(); }
                        finally { reference.Stop(); referenceTask.GetAwaiter().GetResult(); }
                    }
                    File.Move(reference.FinalPath, Path.Combine(folder, "reference-" + quality + ".mp4"));
                    if (rec.AudioUnavailable) throw new Exception("Windows playback endpoint unavailable");
                    File.Move(rec.FinalPath, Path.Combine(folder, "audio-" + quality + ".mp4"));
                }
            }
        }

        [STAThread] public static int Main(string[] args)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Directory.CreateDirectory(args[0]);
            try
            {
                using (var pattern = new Pattern())
                {
                    pattern.Show(); pattern.Refresh();
                    var region = new Rectangle(pattern.Left + 16, pattern.Top + 16, 288, 160);
                    if (args.Length > 1 && args[1] == "motion") { CheckMotionCut(args[0]); return 0; }
                    if (args.Length > 1 && args[1] == "audio") { CheckAudio(args[0], region); return 0; }
                    if (args.Length > 1 && args[1] == "quick")
                    {
                        CheckPlaybackClock(); CheckGifColours(args[0]); CheckGifGradient(); CheckGifOptimization(args[0]); CheckOptions(args[0]);
                        CheckGifBackground(args[0]); CheckGifHolds(args[0]); CheckStopBeforeCapture(args[0], region); CheckCountdown(args[0], region);
                        CheckQuickCapture(args[0], region); CheckBackground(args[0]); CheckShortcutRecovery(args[0]); return 0;
                    }
                    foreach (bool gif in new bool[] { false, true })
                    {
                        int extraMs = args.Length > 1 && !gif ? 65000 : 0;
                        var prefs = new Preferences(Path.Combine(args[0], "ready-preferences.txt")) { Folder = args[0], Gif = !gif, QuickCapture = false, CountdownSeconds = 0, Video60Fps = true, VideoQuality = Quality.Small, GifQuality = Quality.High };
                        using (var picker = new Picker(prefs))
                        {
                            picker.Shown += delegate
                            {
                                picker.BeginInvoke((Action)delegate
                                {
                                    Point a = picker.PointToClient(region.Location);
                                    Point b = picker.PointToClient(new Point(region.Right, region.Bottom));
                                    SendMessage(picker.Handle, 0x201, (IntPtr)1, Coords(b));
                                    SendMessage(picker.Handle, 0x200, (IntPtr)1, Coords(a));
                                    SendMessage(picker.Handle, 0x202, IntPtr.Zero, Coords(a));
                                });
                            };
                            if (picker.ShowDialog() != DialogResult.OK || picker.Selection != region)
                                throw new Exception("Drag selection failed.");
                        }
                        using (var bar = new RecordBar(region, prefs))
                        using (var drive = new Timer { Interval = 100 })
                        {
                            int countBefore = Directory.GetFiles(args[0], "Bean *").Length;
                            var wall = Stopwatch.StartNew(); int step = -1;
                            drive.Tick += delegate
                            {
                                if (step == -1 && wall.ElapsedMilliseconds > 600)
                                {
                                    if (bar.Duration != TimeSpan.Zero || Directory.GetFiles(args[0], "Bean *").Length != countBefore)
                                        throw new Exception("Recording started before confirmation.");
                                    // Starting capture can pump window messages before the click returns.
                                    drive.Stop();
                                    FormatOption(bar, gif ? "GIF" : "MP4").PerformClick();
                                    Click(bar, "Start"); wall.Restart(); step++;
                                    drive.Start();
                                }
                                else if (step == 0 && wall.ElapsedMilliseconds > 950) { step++; Click(bar, "Pause"); }
                                else if (step == 1 && wall.ElapsedMilliseconds > 2050) { step++; Click(bar, "Resume"); }
                                else if (step == 2 && wall.ElapsedMilliseconds > 3200 + extraMs) { step++; Click(bar, "✓  Finish"); }
                            };
                            drive.Start(); bar.ShowDialog(); drive.Stop();
                            if (bar.Saved == null || !File.Exists(bar.Saved) || step != 3) throw new Exception("Save failed.");
                            if (bar.Duration.TotalSeconds < 1.2 + extraMs / 1000 || bar.Duration.TotalSeconds > 2.8 + extraMs / 1000) throw new Exception("Pause timing failed.");
                            if (Path.GetExtension(bar.Saved) != (gif ? ".gif" : ".mp4")) throw new Exception("Ready switch format mismatch.");
                            Console.WriteLine(bar.Saved + " - active seconds " + bar.Duration.TotalSeconds.ToString("0.00"));
                        }
                    }
                    CheckLauncher(args[0], region);
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
