using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Bean
{
    sealed class Outline : Form
    {
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x20; return p; }
        }
        public Outline(Rectangle area)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; Rectangle outer = area; outer.Inflate(2, 2);
            Bounds = outer; BackColor = BeanForm.Leaf;
            var ring = new Region(new Rectangle(Point.Empty, outer.Size));
            ring.Exclude(new Rectangle(2, 2, area.Width, area.Height)); Region = ring;
        }
    }

    sealed class RecordBar : BeanForm
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, Keys key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        readonly Recording recording = new Recording();
        readonly Rectangle region;
        readonly Preferences prefs;
        readonly Label status, timerText;
        readonly Button pause, finish, discard;
        readonly Timer timer = new Timer { Interval = 150 };
        readonly Outline border;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        bool ending, complete, drop;
        public string Saved { get; private set; }
        public TimeSpan Duration { get { return recording.Elapsed; } }
        public bool LowSpace { get { return recording.LowSpace; } }
        public RecordBar(Rectangle region, Preferences prefs)
        {
            this.region = region; this.prefs = prefs;
            Text = "Bean recording"; TopMost = true; ClientSize = new Size(Px(384), Px(58));
            var work = Screen.FromRectangle(region).WorkingArea;
            int x = Math.Max(work.Left, Math.Min(work.Right - Width, region.Left));
            int below = region.Bottom + Px(6), above = region.Top - Height - Px(6);
            int y = below + Height <= work.Bottom ? below : above >= work.Top ? above : work.Top + Px(10);
            Location = new Point(x, y);
            Logo(this, Box(10, 12, 33, 33));
            status = Caption(this, prefs.Gif ? "REC  ·  GIF" : "REC  ·  MP4", Box(54, 4, 111, 24), 12, true);
            status.ForeColor = Leaf;
            timerText = Caption(this, "00:00", Box(53, 23, 114, 30), 19, true);
            pause = ActionButton(this, "Pause", Box(161, 11, 74, 36), Toggle, "Pause or resume (Ctrl+Shift+Space)");
            finish = ActionButton(this, "✓  Finish", Box(239, 11, 88, 36), delegate { End(false); }, "Finish and save (Ctrl+Shift+Enter)");
            Accent(finish, true);
            discard = ActionButton(this, "×", Box(337, 11, 35, 36), AskDiscard, "Discard this recording");
            border = new Outline(region);
            menu = new ContextMenuStrip();
            menu.Items.Add("Pause / Resume", null, delegate { Toggle(); });
            menu.Items.Add("Finish and save", null, delegate { End(false); });
            menu.Items.Add("Discard…", null, delegate { AskDiscard(); });
            tray = new NotifyIcon { Icon = Icon, Text = "Bean • Recording", ContextMenuStrip = menu };
            tray.DoubleClick += delegate { WindowState = FormWindowState.Normal; Activate(); };
            timer.Tick += delegate { timerText.Text = Clock(recording.Elapsed); };
        }
        internal static string Clock(TimeSpan t)
        { return t.TotalHours >= 1 ? ((long)t.TotalHours) + ":" + t.ToString(@"mm\:ss") : t.ToString(@"mm\:ss"); }
        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            tray.Visible = true;
            bool excluded = SetWindowDisplayAffinity(Handle, 0x11);
            RegisterHotKey(Handle, 1, 0x4006, Keys.Enter);
            RegisterHotKey(Handle, 2, 0x4006, Keys.Space);
            border.Show(this);
            if (!excluded && Bounds.IntersectsWith(region))
            {
                WindowState = FormWindowState.Minimized;
                tray.ShowBalloonTip(3500, "Bean is recording", "Use the Bean tray icon to pause or finish.", ToolTipIcon.Info);
            }
            DwmFlush(); timer.Start();
            try
            {
                await recording.Start(region, prefs.Gif, prefs.Folder);
                if (drop) File.Delete(recording.FinalPath);
                else Saved = recording.FinalPath;
            }
            catch (Exception ex)
            {
                string help = File.Exists(recording.PartialPath) ? "\n\nPartial file: " + recording.PartialPath : "";
                MessageBox.Show("Bean couldn’t finish this recording.\n\n" + ex.Message + help, "Bean", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { complete = true; timer.Stop(); tray.Visible = false; border.Close(); Close(); }
        }
        void Toggle()
        {
            if (ending) return;
            recording.Pause(!recording.Paused);
            pause.Text = recording.Paused ? "Resume" : "Pause";
            status.Text = recording.Paused ? "PAUSED" : prefs.Gif ? "REC  ·  GIF" : "REC  ·  MP4";
            border.BackColor = recording.Paused ? Muted : Leaf;
            tray.Text = recording.Paused ? "Bean • Paused" : "Bean • Recording";
        }
        void AskDiscard()
        {
            if (ending) return;
            bool wasPaused = recording.Paused;
            if (!wasPaused) Toggle();
            if (MessageBox.Show(this, "Discard this recording?", "Bean", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes) End(true);
            else if (!wasPaused) Toggle();
        }
        void End(bool discardClip)
        {
            if (ending) return;
            ending = true; drop = discardClip; status.Text = discardClip ? "DISCARDING" : "SAVING";
            pause.Enabled = finish.Enabled = discard.Enabled = false;
            menu.Enabled = false; recording.Stop();
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        { if (!complete) { e.Cancel = true; End(false); } base.OnFormClosing(e); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312) { if (m.WParam.ToInt32() == 1) End(false); else Toggle(); }
            base.WndProc(ref m);
        }
        protected override void OnHandleDestroyed(EventArgs e)
        { UnregisterHotKey(Handle, 1); UnregisterHotKey(Handle, 2); base.OnHandleDestroyed(e); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); tray.Dispose(); menu.Dispose(); border.Dispose(); }
            base.Dispose(disposing);
        }
    }

    sealed class Receipt : BeanForm
    {
        public Receipt(string path, TimeSpan duration, bool lowSpace)
        {
            StartPosition = FormStartPosition.CenterScreen;
            Text = "Bean • Recording saved"; ClientSize = new Size(Px(442), Px(202));
            Logo(this, Box(17, 16, 43, 43));
            Caption(this, lowSpace ? "Saved • disk almost full" : "Recording saved", Box(73, 12, 310, 32), 22, true);
            string size = new FileInfo(path).Length < 1048576
                ? Math.Ceiling(new FileInfo(path).Length / 1024.0) + " KB" : (new FileInfo(path).Length / 1048576.0).ToString("0.0") + " MB";
            Caption(this, Path.GetExtension(path).TrimStart('.').ToUpperInvariant() + "   ·   " + RecordBar.Clock(duration) + "   ·   " + size,
                Box(74, 44, 288, 22), 13, false).ForeColor = Leaf;
            Caption(this, Path.GetFileName(path), Box(20, 78, 404, 28), 15, true);
            Caption(this, Path.GetDirectoryName(path), Box(20, 104, 404, 23), 13, false).ForeColor = Muted;
            Accent(ActionButton(this, "Play clip", Box(20, 146, 104, 36), delegate { App.Open(path); }, "Open the saved recording"), true);
            ActionButton(this, "Open folder", Box(130, 146, 119, 36), delegate { App.Open(Path.GetDirectoryName(path)); }, "Open the recording folder");
            ActionButton(this, "Record again", Box(276, 146, 146, 36), delegate { DialogResult = DialogResult.Retry; Close(); }, "Select a new area");
            ActionButton(this, "×", Box(392, 15, 30, 30), Close, "Close Bean");
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        { if (key == Keys.Escape) { Close(); return true; } return base.ProcessCmdKey(ref msg, key); }
    }
}