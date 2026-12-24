using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Bean
{
    static class App
    {
        internal static string DisplayName { get { return "Bean " + Updates.Installed.ToString(3); } }
        [STAThread] static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            try
            {
                bool background = Array.Exists(args, arg => string.Equals(arg, "--background", StringComparison.OrdinalIgnoreCase));
                bool first;
                using (var activation = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset,
                    @"Local\Bean.ScreenRecorder.Activate.1", out first))
                {
                    if (!first) { if (!background) activation.Set(); return; }
                    using (var home = new Home(new Preferences(), background))
                    {
                        // Create the UI handle before another launch can wake this instance.
                        IntPtr handle = home.Handle;
                        var listener = System.Threading.ThreadPool.RegisterWaitForSingleObject(activation, delegate
                        {
                            try { home.BeginInvoke((Action)home.BringBack); }
                            catch (InvalidOperationException) { }
                        }, null, -1, false);
                        home.FormClosed += delegate { Application.ExitThread(); };
                        try
                        {
                            if (!background) home.Show();
                            Application.Run();
                        }
                        finally { listener.Unregister(null); }
                    }
                }
            }
            catch (Exception e) { MessageBox.Show(e.Message, "Bean", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
        internal static void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception e) { MessageBox.Show(e.Message, "Bean"); }
        }
    }

    sealed class Preferences
    {
        static readonly string defaultPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bean", "preferences.txt");
        public string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Bean");
        public bool Gif;
        readonly string path;
        public Quality VideoQuality = Quality.Balanced, GifQuality = Quality.Balanced;
        public bool QuickCapture = true;
        public bool OpenFolderAfterSave = true;
        public const int MaxCountdownSeconds = 60;
        public bool CountdownEnabled = true;
        public int CountdownDelay { get; private set; }
        public int CountdownSeconds
        {
            get { return CountdownEnabled ? CountdownDelay : 0; }
            set
            {
                CountdownEnabled = value > 0;
                if (CountdownEnabled) CountdownDelay = value;
            }
        }
        public bool CountdownSound = true;
        public bool Video60Fps;
        public int GifColors = 256;
        public bool GifDither = true;
        public string AudioDeviceId = "", AudioDeviceName = "";
        AudioQuality audio = AudioQuality.Compact;
        public AudioQuality LastAudioQuality { get; private set; }
        public AudioQuality Audio
        {
            get { return audio; }
            set { audio = value; if (value != AudioQuality.Off) LastAudioQuality = value; }
        }
        public Keys Shortcut = CaptureShortcut.Default;
        public GifOptimization Optimization = GifOptimization.Balanced;
        public Preferences() : this(defaultPath) { }
        internal Preferences(string path)
        {
            this.path = path;
            CountdownDelay = 3;
            LastAudioQuality = AudioQuality.Compact;
            if (!File.Exists(path)) return;
            string[] lines = File.ReadAllLines(path);
            Gif = lines.Length > 0 && lines[0] == "gif";
            if (lines.Length > 1 && Path.IsPathRooted(lines[1])) Folder = lines[1];
            if (lines.Length > 2) VideoQuality = ParseQuality(lines[2]);
            if (lines.Length > 3) GifQuality = ParseQuality(lines[3]);
            if (lines.Length > 4) QuickCapture = lines[4] != "panel";
            Video60Fps = lines.Length > 5 && lines[5] == "60";
            if (lines.Length > 6 && (lines[6] == "64" || lines[6] == "128")) GifColors = int.Parse(lines[6]);
            GifDither = lines.Length <= 7 || lines[7] != "plain";
            GifOptimization saved;
            if (lines.Length > 8 && Enum.TryParse(lines[8], true, out saved) && Enum.IsDefined(typeof(GifOptimization), saved)) Optimization = saved;
            AudioQuality audio;
            if (lines.Length > 9 && Enum.TryParse(lines[9], true, out audio) && Enum.IsDefined(typeof(AudioQuality), audio)) Audio = audio;
            int chord;
            if (lines.Length > 10 && int.TryParse(lines[10], out chord) && CaptureShortcut.Valid((Keys)chord)) Shortcut = (Keys)chord;
            OpenFolderAfterSave = lines.Length <= 11 || lines[11] != "stay";
            int seconds;
            if (lines.Length > 12 && int.TryParse(lines[12], out seconds) && seconds >= 0 && seconds <= MaxCountdownSeconds)
                CountdownSeconds = seconds;
            CountdownSound = lines.Length <= 13 || lines[13] != "mute";
            if (!CountdownEnabled && lines.Length > 14 && int.TryParse(lines[14], out seconds) && seconds > 0 && seconds <= MaxCountdownSeconds)
                CountdownDelay = seconds;
            if (Audio == AudioQuality.Off && lines.Length > 15 && Enum.TryParse(lines[15], true, out audio) &&
                audio != AudioQuality.Off && Enum.IsDefined(typeof(AudioQuality), audio)) LastAudioQuality = audio;
            if (lines.Length > 16 && lines[16].Length > 0)
            {
                AudioDeviceId = lines[16];
                AudioDeviceName = lines.Length > 17 ? lines[17] : "Saved playback device";
            }
        }
        static Quality ParseQuality(string value)
        {
            Quality quality;
            return Enum.TryParse(value, true, out quality) && Enum.IsDefined(typeof(Quality), quality) ? quality : Quality.Balanced;
        }
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllLines(temp, new string[] { Gif ? "gif" : "mp4", Folder, VideoQuality.ToString(), GifQuality.ToString(), QuickCapture ? "quick" : "panel", Video60Fps ? "60" : "preset", GifColors.ToString(), GifDither ? "dither" : "plain", Optimization.ToString(), Audio.ToString(), ((int)Shortcut).ToString(), OpenFolderAfterSave ? "open" : "stay", CountdownSeconds.ToString(), CountdownSound ? "tick" : "mute", CountdownDelay.ToString(), LastAudioQuality.ToString(), AudioDeviceId, AudioDeviceName });
                    if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            catch (Exception e) { MessageBox.Show("Bean can use this choice for this session. " + e.Message, "Preferences"); }
        }
    }

    class BeanForm : Form
    {
        internal static readonly Color Ink = Color.FromArgb(27, 37, 35), Soft = Color.FromArgb(53, 66, 60),
            Leaf = Color.FromArgb(197, 237, 155), Paper = Color.FromArgb(249, 248, 236), Muted = Color.FromArgb(184, 197, 183);
        [DllImport("user32.dll")] internal static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
        readonly ToolTip tips = new ToolTip();
        protected readonly float scale;
        protected int Px(int v) { return (int)Math.Round(v * scale); }
        protected BeanForm()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = Math.Max(1, g.DpiX / 96f);
            AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual; KeyPreview = true;
            BackColor = Ink; ForeColor = Paper; Font = Typeface(14, false);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); Text = "Bean";
        }
        protected string ChooseRecordingFolder(string folder)
        {
            using (var dialog = new FolderBrowserDialog { Description = "Save Bean recordings in", SelectedPath = folder })
                return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
        }
        protected Font Typeface(int px, bool bold)
        { return new Font("Segoe UI", Px(px), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }
        protected Rectangle Box(int x, int y, int w, int h) { return new Rectangle(Px(x), Px(y), Px(w), Px(h)); }
        protected Button ActionButton(Control parent, string label, Rectangle bounds, Action action, string hint)
        {
            var button = new Button { Text = label, Bounds = bounds, FlatStyle = FlatStyle.Flat,
                BackColor = Soft, ForeColor = Paper, Cursor = Cursors.Hand, TabStop = true,
                AccessibleName = String.IsNullOrEmpty(hint) ? label : hint };
            button.FlatAppearance.BorderSize = 0;
            button.Click += delegate { action(); }; parent.Controls.Add(button);
            if (!String.IsNullOrEmpty(hint)) tips.SetToolTip(button, hint);
            return button;
        }
        protected void SetHint(Button button, string text)
        { button.AccessibleName = text; tips.SetToolTip(button, text); }
        protected Label Caption(Control parent, string label, Rectangle bounds, int fontSize, bool bold)
        {
            var c = new Label { Text = label, Bounds = bounds, Font = Typeface(fontSize, bold),
                ForeColor = Paper, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true };
            parent.Controls.Add(c); return c;
        }
        protected void Logo(Control parent, Rectangle bounds)
        {
            var picture = new PictureBox { Bounds = bounds, Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom };
            parent.Controls.Add(picture);
            picture.Disposed += delegate { picture.Image.Dispose(); };
        }
        protected void Accent(Button b, bool active)
        { b.BackColor = active ? Leaf : Soft; b.ForeColor = active ? Ink : Paper; }
        protected override void Dispose(bool disposing)
        { if (disposing) tips.Dispose(); base.Dispose(disposing); }
    }

    sealed class AudioSwitch : CheckBox
    {
        readonly Preferences prefs;
        public AudioSwitch(Preferences prefs, FormatSwitch format, Rectangle bounds)
        {
            this.prefs = prefs;
            Bounds = bounds;
            Padding = new Padding(bounds.Height / 3, 0, 0, 0);
            BackColor = BeanForm.Soft;
            ForeColor = BeanForm.Paper;
            AccessibleName = "Record system audio";
            Cursor = Cursors.Hand;
            Click += delegate
            {
                prefs.Audio = Checked ? prefs.LastAudioQuality : AudioQuality.Off;
                prefs.Save();
                RefreshSelection();
            };
            format.SelectionChanged += delegate { RefreshSelection(); };
            RefreshSelection();
        }
        public void RefreshSelection()
        {
            Enabled = !prefs.Gif;
            Checked = !prefs.Gif && prefs.Audio != AudioQuality.Off;
            Text = prefs.Gif ? "GIF is silent" : Checked ? "Sound on" : "Muted";
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (!prefs.Gif) { base.OnPaint(e); return; }
            // The system disabled checkbox text is dark on Bean's dark background.
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, BeanForm.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    sealed class CountdownSwitch : CheckBox
    {
        readonly Preferences prefs;
        readonly bool labelledAbove;
        public CountdownSwitch(Preferences prefs, Rectangle bounds, bool labelledAbove = false)
        {
            this.prefs = prefs;
            Bounds = bounds;
            this.labelledAbove = labelledAbove;
            AccessibleName = "Countdown";
            if (labelledAbove)
            {
                BackColor = BeanForm.Soft;
                Padding = new Padding(Math.Max(6, bounds.Height / 3), 0, 0, 0);
            }
            ForeColor = BeanForm.Paper;
            Cursor = Cursors.Hand;
            RefreshSelection();
            CheckedChanged += delegate
            {
                if (Checked == prefs.CountdownEnabled) return;
                prefs.CountdownEnabled = Checked;
                prefs.Save();
            };
        }
        public void RefreshSelection()
        {
            Text = labelledAbove ? prefs.CountdownDelay + (prefs.CountdownDelay == 1 ? " second" : " seconds")
                                 : "Countdown (" + prefs.CountdownDelay + " s)";
            Checked = prefs.CountdownEnabled;
        }
    }

    sealed class FormatSwitch : Panel
    {
        readonly Preferences prefs;
        readonly RadioButton mp4, gif;
        public event EventHandler SelectionChanged;

        public FormatSwitch(Preferences prefs, Rectangle bounds)
        {
            this.prefs = prefs; Bounds = bounds; AccessibleName = "Recording format";
            mp4 = Option("MP4", false, 0, Width / 2 - 1);
            gif = Option("GIF", true, Width / 2 + 1, Width - Width / 2 - 1);
            RefreshSelection();
        }
        RadioButton Option(string label, bool isGif, int left, int width)
        {
            var option = new RadioButton { Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat,
                AccessibleName = label, Text = label, TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(left, 0, width, Height), BackColor = BeanForm.Soft,
                ForeColor = BeanForm.Paper, Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
            option.FlatAppearance.BorderSize = 0;
            option.FlatAppearance.CheckedBackColor = BeanForm.Leaf;
            option.CheckedChanged += delegate
            {
                bool active = option.Checked;
                option.Text = active ? "✓ " + label : label;
                option.BackColor = active ? BeanForm.Leaf : BeanForm.Soft;
                option.ForeColor = active ? BeanForm.Ink : BeanForm.Paper;
                if (active && prefs.Gif != isGif)
                {
                    prefs.Gif = isGif; prefs.Save();
                    if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                }
            };
            Controls.Add(option); return option;
        }
        public void SelectGif(bool value) { (value ? gif : mp4).Checked = true; }
        public void RefreshSelection() { SelectGif(prefs.Gif); }
    }

    // The picker and quick capture temporarily own Escape.
    class MarqueeForm : BeanForm
    {
        const int EscapeHotkey = 27;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, Keys key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
        bool ownsEscape;

        protected void WatchEscape()
        {
            if (!ownsEscape) ownsEscape = RegisterHotKey(Handle, EscapeHotkey, 0x4000, Keys.Escape);
        }
        protected void ReleaseEscape()
        {
            if (!ownsEscape) return;
            UnregisterHotKey(Handle, EscapeHotkey);
            ownsEscape = false;
        }
        protected override void OnShown(EventArgs e)
        {
            WatchEscape();
            base.OnShown(e);
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseEscape();
            base.OnHandleDestroyed(e);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312 && m.WParam.ToInt32() == EscapeHotkey)
            {
                if (ownsEscape && Enabled && Visible) Close();
                return;
            }
            base.WndProc(ref m);
        }
    }

    sealed class Picker : MarqueeForm
    {
        readonly Preferences prefs;
        readonly Bitmap desktop;
        readonly Panel dock;
        readonly Label instruction;
        readonly FormatSwitch format;
        readonly CountdownSwitch countdown;
        readonly AudioSwitch audio;
        Point anchor, current;
        bool dragging;
        public Rectangle Selection { get; private set; }
        readonly Func<Keys, bool> setShortcut;
        public static Picker TryCreate(Preferences prefs, Func<Keys, bool> setShortcut)
        {
            while (true)
            {
                try { return new Picker(prefs, setShortcut); }
                catch (ExternalException error)
                {
                    if (MessageBox.Show("Bean couldn’t capture the desktop. Check that your display is available and try again.\n\n" +
                        error.Message, "Bean", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry)
                        return null;
                }
            }
        }

        public Picker(Preferences prefs, Func<Keys, bool> setShortcut = null)
        {
            this.prefs = prefs; this.setShortcut = setShortcut;
            Rectangle all = SystemInformation.VirtualScreen;
            Bounds = all; TopMost = true; DoubleBuffered = true; Cursor = Cursors.Cross;
            try
            {
                desktop = new Bitmap(all.Width, all.Height);
                using (Graphics g = Graphics.FromImage(desktop)) g.CopyFromScreen(all.Location, Point.Empty, all.Size);
            }
            catch
            {
                Dispose();
                throw;
            }
            Rectangle display = Screen.FromPoint(Cursor.Position).WorkingArea;
            bool compact = display.Width < Px(838);
            dock = new Panel { BackColor = Ink, Cursor = Cursors.Default,
                Size = compact ? new Size(Px(448), Px(138)) : new Size(Px(814), Px(76)) };
            dock.Location = new Point(display.Left - all.Left + (display.Width - dock.Width) / 2, display.Top - all.Top + Px(28));
            Controls.Add(dock);
            Logo(dock, Box(12, 19, 38, 38));
            Caption(dock, App.DisplayName, Box(58, 10, 174, 29), 22, true);
            instruction = Caption(dock, "", Box(59, 39, 177, 22), 13, false);
            instruction.ForeColor = Muted; UpdateInstruction();

            int left = compact ? 12 : 240, top = compact ? 69 : 7;
            Caption(dock, "Format", Box(left, top, 144, 22), 13, true).ForeColor = Muted;
            format = new FormatSwitch(prefs, Box(left, top + 24, 144, 34));
            dock.Controls.Add(format);
            Caption(dock, "System audio", Box(left + 156, top, 128, 22), 13, true).ForeColor = Muted;
            audio = new AudioSwitch(prefs, format, Box(left + 156, top + 24, 128, 34));
            dock.Controls.Add(audio);
            Caption(dock, "Countdown", Box(left + 296, top, 128, 22), 13, true).ForeColor = Muted;
            countdown = new CountdownSwitch(prefs, Box(left + 296, top + 24, 128, 34), true);
            dock.Controls.Add(countdown);

            int actions = compact ? 310 : 676;
            ActionButton(dock, "Folder…", Box(actions, 7, 86, 29), PickFolder, "Choose where to save recordings");
            ActionButton(dock, "Settings", Box(actions, 40, 86, 29), ShowSettings, "Quality and startup settings");
            ActionButton(dock, "×", Box(actions + 94, 21, 34, 34), Close, "Cancel selection (Esc)");
        }
        void UpdateInstruction()
        { instruction.Text = prefs.QuickCapture ? "Drag to record · Esc cancels" : "Drag to select an area"; }
        void ShowSettings()
        {
            ReleaseEscape();
            try { using (var settings = new Settings(prefs, setShortcut)) settings.ShowDialog(this); }
            finally { UpdateInstruction(); audio.RefreshSelection(); countdown.RefreshSelection(); WatchEscape(); }
        }
        void PickFolder()
        {
            ReleaseEscape();
            try
            {
                string selected = ChooseRecordingFolder(prefs.Folder);
                if (selected != null) { prefs.Folder = selected; prefs.Save(); }
            }
            finally { WatchEscape(); }
        }
        static Rectangle Area(Point a, Point b)
        { return Rectangle.FromLTRB(Math.Min(a.X,b.X), Math.Min(a.Y,b.Y), Math.Max(a.X,b.X), Math.Max(a.Y,b.Y)); }
        Rectangle Badge(Rectangle selection)
        {
            int x = Math.Max(0, Math.Min(selection.Left, ClientSize.Width - Px(122)));
            int y = selection.Top >= Px(27) ? selection.Top - Px(27) : selection.Top;
            return new Rectangle(x, y, Px(122), Px(26));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var r = dragging ? Area(anchor, current) : Rectangle.Empty;
            bool showSelection = r.Width > 0 && r.Height > 0;
            var clip = e.ClipRectangle;
            e.Graphics.DrawImage(desktop, clip, clip, GraphicsUnit.Pixel);
            using (var shade = new SolidBrush(Color.FromArgb(104, 11, 20, 16)))
            using (var outside = new Region(clip))
            {
                if (showSelection) outside.Exclude(r);
                e.Graphics.FillRegion(shade, outside);
            }
            if (!showSelection) return;
            using (var pen = new Pen(Leaf, Px(2))) e.Graphics.DrawRectangle(pen, r);
            string text = r.Width + " × " + r.Height;
            var badge = Badge(r);
            using (var brush = new SolidBrush(Ink)) e.Graphics.FillRectangle(brush, badge);
            TextRenderer.DrawText(e.Graphics, text, Font, badge, Leaf, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            anchor = current = e.Location; dragging = true; Capture = true; dock.Hide();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging) return;
            var next = new Point(Math.Max(0, Math.Min(ClientSize.Width, e.X)), Math.Max(0, Math.Min(ClientSize.Height, e.Y)));
            if (next == current) return;
            var before = Area(anchor, current);
            current = next;
            var after = Area(anchor, current);
            // Keep the shared interior untouched. Include both outlines and the size badge as it moves.
            int edge = Px(2);
            var interior = Rectangle.Inflate(Rectangle.Intersect(before, after), -edge, -edge);
            using (var dirty = new Region(Rectangle.Inflate(Rectangle.Union(before, after), edge, edge)))
            {
                if (interior.Width > 0 && interior.Height > 0) dirty.Exclude(interior);
                dirty.Union(Badge(before));
                dirty.Union(Badge(after));
                Invalidate(dirty);
            }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !dragging) return;
            dragging = false; Capture = false;
            var r = Area(anchor, new Point(Math.Max(0, Math.Min(ClientSize.Width, e.X)), Math.Max(0, Math.Min(ClientSize.Height, e.Y))));
            if (r.Width < 16 || r.Height < 16) { dock.Show(); Invalidate(); return; }
            r.Offset(Location); SelectArea(r);
        }
        internal void SelectArea(Rectangle r) { Selection = r; DialogResult = DialogResult.OK; Close(); }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape) { Close(); return true; }
            if (key == Keys.G || key == Keys.M) { format.SelectGif(key == Keys.G); return true; }
            if (key == (Keys.Control | Keys.A)) { SelectArea(Screen.FromPoint(Cursor.Position).Bounds); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }
        protected override void Dispose(bool disposing)
        { if (disposing && desktop != null) desktop.Dispose(); base.Dispose(disposing); }
    }
}
