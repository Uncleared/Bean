using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Media;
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
        readonly Label count;
        readonly Rectangle inside;
        public Outline(Rectangle area, int side)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; Rectangle outer = area; outer.Inflate(2, 2);
            Bounds = outer; BackColor = BeanForm.Leaf;
            inside = new Rectangle(2, 2, area.Width, area.Height);
            count = new Label { Size = new Size(side, side), Location = new Point((outer.Width - side) / 2, (outer.Height - side) / 2),
                BackColor = BeanForm.Ink, ForeColor = BeanForm.Leaf, TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", side * 0.62f, FontStyle.Bold, GraphicsUnit.Pixel), Visible = false };
            Controls.Add(count);
            SetOutlineRegion(false);
        }
        void SetOutlineRegion(bool showCount)
        {
            var ring = new Region(ClientRectangle);
            ring.Exclude(inside);
            if (showCount) ring.Union(count.Bounds);
            Region = ring;
        }
        public void ShowCount(int seconds)
        {
            if (!inside.Contains(count.Bounds)) return;
            count.Text = seconds.ToString();
            if (!count.Visible) { SetOutlineRegion(true); count.Show(); }
        }
        public void ClearCount()
        {
            if (count.Visible) { count.Hide(); SetOutlineRegion(false); }
        }
    }

    sealed class RecordBar : MarqueeForm
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, Keys key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        readonly Recording recording = new Recording();
        readonly Rectangle region;
        readonly Preferences prefs;
        readonly Label status, timerText;
        readonly Button pause, finish, discard;
        readonly Panel readyOptions, recordingStatus;
        readonly Label audioStatus;
        readonly Panel audioLevel;
        long lastSound;
        readonly Timer timer = new Timer { Interval = 150 };
        readonly Stopwatch countdownClock = new Stopwatch();
        readonly SoundPlayer tickSound = new SoundPlayer(typeof(RecordBar).Assembly.GetManifestResourceStream("Bean.Tick.wav"));
        int lastCount;
        readonly Outline border;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        bool started, ending, complete, drop;
        public string Saved { get; private set; }
        public TimeSpan Duration { get { return recording.Elapsed; } }
        public bool AudioUnavailable { get { return recording.AudioUnavailable; } }
        public bool AudioSilent { get { return recording.AudioSilent; } }
        bool WithAudio { get { return !prefs.Gif && prefs.Audio != AudioQuality.Off; } }
        public bool LowSpace { get { return recording.LowSpace; } }
        public RecordBar(Rectangle region, Preferences prefs)
        {
            this.region = region; this.prefs = prefs;
            Text = "Bean • Area ready"; TopMost = true;
            ClientSize = new Size(Px(prefs.QuickCapture ? (WithAudio ? 486 : 384) : 470), Px(58));
            var work = Screen.FromRectangle(region).WorkingArea;
            int x = Math.Max(work.Left, Math.Min(work.Right - Width, region.Left));
            int below = region.Bottom + Px(6), above = region.Top - Height - Px(6);
            int y = below + Height <= work.Bottom ? below : above >= work.Top ? above : work.Top + Px(10);
            Location = new Point(x, y);
            recordingStatus = new Panel { Bounds = Box(0, 0, 161, 58), Visible = prefs.QuickCapture };
            Controls.Add(recordingStatus);
            Logo(recordingStatus, Box(10, 12, 33, 33));
            status = Caption(recordingStatus, "AREA READY", Box(54, 4, 107, 24), 12, true);
            status.ForeColor = Leaf;
            timerText = Caption(recordingStatus, "00:00", Box(53, 23, 108, 30), 19, true);
            pause = ActionButton(this, "Start", Box(161, 11, 74, 36), delegate
            {
                if (started) Toggle(); else StartWhenReady();
            }, "Start recording");
            Accent(pause, true);
            finish = ActionButton(this, "Cancel", Box(239, 11, 88, 36), delegate
            {
                if (started) End(false); else Close();
            }, "Cancel selected area");
            discard = ActionButton(this, "×", Box(337, 11, 35, 36), AskDiscard, "Discard this recording");
            if (!prefs.QuickCapture)
            {
                readyOptions = new Panel { Bounds = Box(0, 0, 288, 58), BackColor = Ink };
                Caption(readyOptions, "Format", Box(10, 0, 141, 20), 12, true).ForeColor = Muted;
                var format = new FormatSwitch(prefs, Box(10, 21, 141, 30));
                readyOptions.Controls.Add(format);
                Caption(readyOptions, "System audio", Box(161, 0, 121, 20), 12, true).ForeColor = Muted;
                readyOptions.Controls.Add(new AudioSwitch(prefs, format, Box(161, 21, 121, 30)));
                Controls.Add(readyOptions);
                pause.Left = Px(292);
                finish.Left = Px(372);
            }
            audioStatus = Caption(this, "Audio", Box(161, 8, 92, 24), 13, true);
            audioStatus.Visible = false;
            audioLevel = new Panel { Bounds = Box(161, 35, 90, 6), BackColor = Soft, Visible = false };
            audioLevel.Controls.Add(new Panel { BackColor = Leaf, Width = 0, Height = audioLevel.Height });
            Controls.Add(audioLevel);
            discard.Visible = false;
            border = new Outline(region, Px(72));
            menu = new ContextMenuStrip();
            menu.Items.Add("Pause / Resume", null, delegate { Toggle(); });
            menu.Items.Add("Finish and save", null, delegate { End(false); });
            menu.Items.Add("Discard…", null, delegate { AskDiscard(); });
            tray = new NotifyIcon { Icon = Icon, Text = "Bean • Recording", ContextMenuStrip = menu };
            tray.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { WindowState = FormWindowState.Normal; Activate(); } };
            timer.Tick += delegate { UpdateTimer(); };
        }
        internal static string Clock(TimeSpan t)
        { return t.TotalHours >= 1 ? ((long)t.TotalHours) + ":" + t.ToString(@"mm\:ss") : t.ToString(@"mm\:ss"); }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            border.Show(this);
            Activate();
            if (prefs.QuickCapture) StartWhenReady();
        }
        protected override bool ProcessCmdKey(ref Message m, Keys key)
        {
            if (key == Keys.Escape && (!started || prefs.QuickCapture)) { Close(); return true; }
            if (!started && key == Keys.Enter) { StartWhenReady(); return true; }
            return base.ProcessCmdKey(ref m, key);
        }
        internal void StartWhenReady()
        {
            if (started || countdownClock.IsRunning || !Visible || IsDisposed) return;
            if (readyOptions != null)
            {
                readyOptions.Hide();
                recordingStatus.Show();
            }
            int extra = WithAudio ? 102 : 0;
            ClientSize = new Size(Px(384 + extra), Px(58));
            var work = Screen.FromRectangle(region).WorkingArea;
            Left = Math.Max(work.Left, Math.Min(Left, work.Right - Width));
            pause.Left = Px(161 + extra);
            finish.Left = Px(239 + extra);
            discard.Left = Px(337 + extra);
            if (prefs.CountdownSeconds == 0) { StartRecording(); return; }
            Text = "Bean • Countdown";
            status.Text = "STARTING IN";
            pause.Visible = false;
            countdownClock.Start();
            UpdateTimer();
            timer.Start();
        }
        void UpdateTimer()
        {
            if (!countdownClock.IsRunning)
            {
                var elapsed = recording.Elapsed;
                timerText.Text = Clock(elapsed);
                if (audioStatus.Visible)
                {
                    int level = recording.TakeAudioPeak();
                    bool paused = recording.Paused;
                    if (level >= AudioTrack.SignalThreshold || paused) lastSound = elapsed.Ticks;
                    bool quiet = elapsed.Ticks - lastSound >= 3 * TimeSpan.TicksPerSecond;
                    audioStatus.Text = quiet ? "No signal" : "Audio";
                    audioStatus.ForeColor = quiet ? Color.Khaki : Muted;
                    double db = 20 * Math.Log10(Math.Max(1, level) / 32768.0);
                    audioLevel.Controls[0].Width = paused ? 0 : (int)(audioLevel.Width * Math.Max(0, 1 + db / 66));
                }
                return;
            }
            int remaining = prefs.CountdownSeconds - (int)countdownClock.Elapsed.TotalSeconds;
            if (remaining <= 0) { StartRecording(); return; }
            if (remaining == lastCount) return;
            lastCount = remaining;
            timerText.Text = remaining + " s";
            border.ShowCount(remaining);
            if (prefs.CountdownSound) tickSound.Play();
        }
        async void StartRecording()
        {
            countdownClock.Reset();
            border.ClearCount();
            timerText.Text = "00:00";
            pause.Visible = true;
            if (!prefs.QuickCapture) ReleaseEscape();
            started = true;
            audioStatus.Visible = audioLevel.Visible = WithAudio;
            Text = "Bean recording";
            status.Text = prefs.Gif ? "REC  ·  GIF" : "REC  ·  MP4";
            pause.Text = "Pause"; SetHint(pause, "Pause or resume (Ctrl+Shift+Space)"); Accent(pause, false);
            finish.Text = "✓  Finish"; SetHint(finish, "Finish and save (Ctrl+Shift+Enter)"); Accent(finish, true);
            discard.Visible = true;
            tray.Visible = true;
            bool excluded = SetWindowDisplayAffinity(Handle, 0x11);
            RegisterHotKey(Handle, 1, 0x4006, Keys.Enter);
            RegisterHotKey(Handle, 2, 0x4006, Keys.Space);
            if (!excluded && Bounds.IntersectsWith(region))
            {
                WindowState = FormWindowState.Minimized;
                tray.ShowBalloonTip(3500, "Bean is recording", "Use the Bean tray icon to pause or finish.", ToolTipIcon.Info);
            }
            DwmFlush(); timer.Start();
            try
            {
                await recording.Start(region, prefs.Gif, prefs.Folder, prefs.Gif ? prefs.GifQuality : prefs.VideoQuality, prefs.Video60Fps, prefs.GifColors, prefs.GifDither, prefs.Optimization, prefs.Audio, prefs.AudioDeviceId);
                if (recording.FinalPath == null) return;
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
            status.Text = (recording.Paused ? "PAUSED" : "REC") + (prefs.Gif ? "  ·  GIF" : "  ·  MP4");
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
        {
            if (started && !complete) { e.Cancel = true; End(false); }
            else { timer.Stop(); countdownClock.Reset(); }
            base.OnFormClosing(e);
        }
        protected override void WndProc(ref Message m)
        {
            if (started && m.Msg == 0x312)
            {
                if (m.WParam.ToInt32() == 1) End(false);
                else if (m.WParam.ToInt32() == 2) Toggle();
            }
            base.WndProc(ref m);
        }
        protected override void OnHandleDestroyed(EventArgs e)
        { UnregisterHotKey(Handle, 1); UnregisterHotKey(Handle, 2); base.OnHandleDestroyed(e); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); tickSound.Dispose(); tray.Dispose(); menu.Dispose(); border.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
