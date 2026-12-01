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
        static void CheckLauncher(string folder, Rectangle region)
        {
            using (var home = new Home(new Preferences { Folder = folder }))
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
                        step++;
                        home.Controls.OfType<Button>().Single(b => b.Text == "Record").PerformClick();
                    }
                    else if (step == -2 && picker != null && picker.Visible)
                    {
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
                        step++; SendMessage(bar.Handle, 0x312, (IntPtr)27, IntPtr.Zero);
                    }
                    else if (step == 3 && home.Visible && bar == null)
                    {
                        if (!home.TopMost || !EscapeAvailable(home.Handle) || Application.OpenForms.OfType<Outline>().Any(f => f.Visible) ||
                            Directory.GetFiles(folder, "Bean *").Length != count) throw new Exception("Escape failed to clear the prepared area.");
                        step++; SendMessage(home.Handle, 0x312, (IntPtr)23, IntPtr.Zero);
                    }
                    else if (step == 5 && bar != null && bar.Visible)
                    {
                        step++; SendMessage(home.Handle, 0x312, (IntPtr)23, IntPtr.Zero);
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
                        driver.Stop(); step++; home.Close();
                    }
                };
                driver.Start(); Application.Run(home);
                if (step != 8) throw new Exception("Launcher closed early.");
                Console.WriteLine("Floating panel, Escape during drag and after selection, restart, recording, and return after saving passed.");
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
                    CheckLauncher(args[0], region);
                    foreach (bool gif in new bool[] { false, true })
                    {
                        int extraMs = args.Length > 1 && !gif ? 65000 : 0;
                        var prefs = new Preferences { Folder = args[0], Gif = gif };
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
                                    Click(bar, "Start"); wall.Restart(); step++;
                                }
                                else if (step == 0 && wall.ElapsedMilliseconds > 950) { Click(bar, "Pause"); step++; }
                                else if (step == 1 && wall.ElapsedMilliseconds > 2050) { Click(bar, "Resume"); step++; }
                                else if (step == 2 && wall.ElapsedMilliseconds > 3200 + extraMs) { Click(bar, "✓  Finish"); step++; }
                            };
                            drive.Start(); bar.ShowDialog(); drive.Stop();
                            if (bar.Saved == null || !File.Exists(bar.Saved) || step != 3) throw new Exception("Save failed.");
                            if (bar.Duration.TotalSeconds < 1.2 + extraMs / 1000 || bar.Duration.TotalSeconds > 2.8 + extraMs / 1000) throw new Exception("Pause timing failed.");
                            Console.WriteLine(bar.Saved + " - active seconds " + bar.Duration.TotalSeconds.ToString("0.00"));
                        }
                    }
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
