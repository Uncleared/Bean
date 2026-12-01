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
        static IntPtr Coords(Point p) { return (IntPtr)((p.Y << 16) | (p.X & 65535)); }
        static void Click(RecordBar bar, string label)
        { bar.Controls.OfType<Button>().Single(b => b.Text == label).PerformClick(); }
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
                            var wall = Stopwatch.StartNew(); int step = 0;
                            drive.Tick += delegate
                            {
                                if (step == 0 && wall.ElapsedMilliseconds > 950) { Click(bar, "Pause"); step++; }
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