using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Bean
{
    sealed class Home : BeanForm
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, Keys key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int command);
        int captureKeyId = 23;
        Keys registeredShortcut;
        IntPtr captureKeyWindow;
        string captureShortcut;
        readonly Timer shortcutRetry = new Timer { Interval = 3000 };
        readonly Preferences prefs;
        readonly Action<string> openSavedFolder;
        readonly Label message;
        readonly Button record;
        readonly Button play;
        readonly FormatSwitch format;
        readonly CountdownSwitch countdown;
        readonly CheckBox audio;
        Form current;
        RecordBar bar;
        string lastFile;
        bool selecting, exiting, background;
        readonly bool silentStart;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip trayMenu;

        public Home(Preferences prefs, bool startInBackground = false, Action<string> openSavedFolder = null)
        {
            this.prefs = prefs;
            this.openSavedFolder = openSavedFolder ?? App.Open;
            silentStart = background = startInBackground;
            shortcutRetry.Tick += delegate { RestoreShortcut(); };
            Text = App.DisplayName; TopMost = true;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            ClientSize = new Size(Px(388), Px(279));
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(Math.Max(work.Left, work.Right - Width - Px(16)), work.Top + Px(16));

            message = Caption(this, "Ready", Box(30, 9, 224, 26), 13, false);
            message.ForeColor = Muted;
            play = ActionButton(this, "Play last clip", Box(257, 8, 113, 28),
                delegate { if (lastFile != null) App.Open(lastFile); }, "Play this session’s latest recording");
            play.BackColor = Ink; play.ForeColor = Leaf;
            play.Visible = false;

            record = ActionButton(this, "Record", Box(18, 44, 352, 46), SelectRegion, "Choose an area to record");
            Accent(record, true);
            record.Font = Typeface(17, true);
            record.Padding = new Padding(Px(34), 0, 0, 0);
            record.TextAlign = ContentAlignment.MiddleLeft;
            record.Paint += PaintRecord;
            record.TabIndex = 0;

            Caption(this, "Format", Box(18, 103, 180, 23), 13, true).ForeColor = Muted;
            format = new FormatSwitch(prefs, Box(18, 130, 176, 34));
            Controls.Add(format); format.TabIndex = 1;
            Caption(this, "Countdown", Box(214, 103, 156, 23), 13, true).ForeColor = Muted;
            countdown = new CountdownSwitch(prefs, Box(214, 130, 156, 34), true);
            Controls.Add(countdown); countdown.TabIndex = 2;

            Caption(this, "System audio", Box(18, 173, 176, 34), 13, true).ForeColor = Muted;
            audio = new CheckBox { Bounds = Box(214, 173, 156, 34), Padding = new Padding(Px(11), 0, 0, 0),
                BackColor = Soft, ForeColor = Paper, AccessibleName = "Record system audio", Cursor = Cursors.Hand, TabIndex = 3 };
            Controls.Add(audio);
            audio.Click += delegate
            {
                prefs.Audio = audio.Checked ? prefs.LastAudioQuality : AudioQuality.Off;
                prefs.Save();
                RefreshAudio();
            };
            format.SelectionChanged += delegate { RefreshAudio(); };
            RefreshAudio();

            var folder = ActionButton(this, "Open folder", Box(18, 229, 176, 36), OpenFolder, "Open recordings folder");
            var settingsButton = ActionButton(this, "Settings", Box(214, 229, 156, 36), delegate
            {
                using (var settings = new Settings(prefs, TrySetShortcut)) settings.ShowDialog(this);
                countdown.RefreshSelection();
                RefreshAudio();
            }, "Quality and startup settings");
            foreach (Button button in new Button[] { folder, settingsButton })
            {
                button.BackColor = Ink;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.BorderColor = Soft;
                button.FlatAppearance.MouseOverBackColor = Soft;
            }
            folder.TabIndex = 4; settingsButton.TabIndex = 5; play.TabIndex = 6;
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Record area", null, delegate { SelectRegion(); });
            trayMenu.Items.Add("Show panel", null, delegate { ShowPanel(); });
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Quit Bean", null, delegate { Quit(); });
            trayMenu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e) { e.Cancel = selecting || !Enabled; };
            tray = new NotifyIcon { Icon = Icon, ContextMenuStrip = trayMenu, Text = "Bean", Visible = true };
            tray.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) BringBack(); };
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var brush = new SolidBrush(Leaf))
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.FillEllipse(brush, Box(18, 19, 6, 6));
            }
            using (var pen = new Pen(Soft))
                e.Graphics.DrawLine(pen, Px(18), Px(219), ClientSize.Width - Px(18), Px(219));
        }

        void PaintRecord(object sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(Ink)) e.Graphics.FillEllipse(brush, Box(16, 18, 10, 10));
            TextRenderer.DrawText(e.Graphics, captureShortcut, Font, Box(141, 0, 197, 46), Ink,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        void RefreshAudio()
        {
            audio.Enabled = !prefs.Gif;
            audio.Checked = !prefs.Gif && prefs.Audio != AudioQuality.Off;
            audio.Text = prefs.Gif ? "GIF is silent" : audio.Checked ? "Sound on" : "Muted";
        }

        void OpenFolder()
        {
            try { Directory.CreateDirectory(prefs.Folder); App.Open(prefs.Folder); }
            catch (Exception e) { MessageBox.Show(this, e.Message, "Bean"); }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            captureKeyWindow = Handle;
            RestoreShortcut();
        }

        void RestoreShortcut()
        {
            if (TrySetShortcut(prefs.Shortcut)) return;
            if (!HotkeyAvailable && !TryRegisterShortcut(CaptureShortcut.Default))
                TryRegisterShortcut(CaptureShortcut.Default | Keys.Shift);
            shortcutRetry.Start();
            UpdateShortcutLabel();
        }

        internal bool TrySetShortcut(Keys chord)
        {
            if (!TryRegisterShortcut(chord)) return false;
            shortcutRetry.Stop();
            UpdateShortcutLabel();
            return true;
        }

        bool TryRegisterShortcut(Keys chord)
        {
            if (!CaptureShortcut.Valid(chord)) return false;
            if (registeredShortcut == chord) return true;
            // Reserve the replacement before releasing the working shortcut.
            int id = HotkeyAvailable ? (captureKeyId == 23 ? 24 : 23) : 23;
            if (!RegisterHotKey(captureKeyWindow, id, CaptureShortcut.NativeModifiers(chord), chord & Keys.KeyCode)) return false;
            if (HotkeyAvailable) UnregisterHotKey(captureKeyWindow, captureKeyId);
            registeredShortcut = chord; captureKeyId = id;
            return true;
        }

        void UpdateShortcutLabel()
        {
            captureShortcut = CaptureShortcut.Label(registeredShortcut);
            string hint = "Choose an area to record";
            if (shortcutRetry.Enabled)
            {
                captureShortcut = HotkeyAvailable ? "Temporary · " + captureShortcut : "Shortcut busy · retrying";
                hint = CaptureShortcut.Label(prefs.Shortcut) + " is in use. Bean will retry automatically.";
            }
            if (record != null) { SetHint(record, hint); record.Invalidate(); }
            if (tray != null) tray.Text = "Bean · " + captureShortcut;
        }
        internal bool HotkeyAvailable { get { return registeredShortcut != Keys.None; } }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!silentStart && prefs.QuickCapture) BeginInvoke((Action)SelectRegion);
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (HotkeyAvailable) UnregisterHotKey(captureKeyWindow, captureKeyId);
            shortcutRetry.Stop();
            registeredShortcut = Keys.None;
            base.OnHandleDestroyed(e);
        }
        void ShowPanel()
        {
            background = false;
            WindowState = FormWindowState.Normal;
            Show();
            // STARTUPINFO can override the first native ShowWindow call with SW_HIDE.
            if (!IsWindowVisible(Handle)) ShowWindow(Handle, 5); // SW_SHOW
            Activate(); BringToFront();
        }

        internal void Quit()
        {
            exiting = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; background = true; Hide();
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                shortcutRetry.Dispose();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
                if (trayMenu != null) trayMenu.Dispose();
            }
            base.Dispose(disposing);
        }

        internal void BringBack()
        {
            if (current == null && !selecting && Enabled)
            {
                ShowPanel();
                return;
            }
            var target = current ?? Form.ActiveForm ?? this;
            if (!target.Visible) return;
            if (target.WindowState == FormWindowState.Minimized) target.WindowState = FormWindowState.Normal;
            target.Activate(); target.BringToFront();
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312 && HotkeyAvailable && m.WParam.ToInt32() == captureKeyId)
            {
                if (bar != null) bar.StartWhenReady();
                else if (!selecting) BeginInvoke((Action)SelectRegion);
                return;
            }
            base.WndProc(ref m);
        }
        void SelectRegion()
        {
            if (selecting || !Enabled || IsDisposed) return;
            selecting = true; tray.Visible = false;
            string savedFolder = null;
            try
            {
                Hide(); DwmFlush();
                Rectangle region;
                using (var picker = Picker.TryCreate(prefs, TrySetShortcut))
                {
                    if (picker == null) return;
                    current = picker;
                    if (picker.ShowDialog() != DialogResult.OK) return;
                    region = picker.Selection;
                }
                using (bar = new RecordBar(region, prefs))
                {
                    current = bar;
                    bar.ShowDialog();
                    if (bar.Saved != null)
                    {
                        lastFile = bar.Saved; play.Visible = true;
                        if (prefs.OpenFolderAfterSave) savedFolder = Path.GetDirectoryName(lastFile);
                        message.Text = bar.LowSpace ? "Saved • Disk almost full" : bar.AudioUnavailable ? "Saved • Audio interrupted" : "Saved   ·   " + RecordBar.Clock(bar.Duration) + "   ·   " + Path.GetExtension(lastFile).TrimStart('.').ToUpperInvariant();
                    }
                }
            }
            finally
            {
                current = null; bar = null; selecting = false;
                format.RefreshSelection();
                countdown.RefreshSelection();
                RefreshAudio();
                tray.Visible = true;
                if (!background) ShowPanel();
            }
            if (savedFolder != null) openSavedFolder(savedFolder);
        }
    }
}
