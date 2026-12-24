using System;
using System.Drawing;
using System.Windows.Forms;

namespace Bean
{
    enum Quality { Small, Balanced, High }

    sealed class EncodingPreset
    {
        public readonly int VideoEdge, VideoFps, GifEdge, GifFps, VideoEncoderQuality;
        readonly int minimumRate, maximumRate;
        readonly double bitsPerPixel;

        EncodingPreset(int videoEdge, int videoFps, int minRate, int maxRate, double bits, int encoderQuality, int gifEdge, int gifFps)
        {
            VideoEdge = videoEdge; VideoFps = videoFps; minimumRate = minRate;
            maximumRate = maxRate; bitsPerPixel = bits; VideoEncoderQuality = encoderQuality; GifEdge = gifEdge; GifFps = gifFps;
        }
        static readonly EncodingPreset small = new EncodingPreset(854, 15, 90000, 700000, 1.4, 56, 480, 8);
        static readonly EncodingPreset balanced = new EncodingPreset(1280, 20, 180000, 1800000, 2, 64, 640, 10);
        static readonly EncodingPreset high = new EncodingPreset(1920, 30, 350000, 5500000, 3.2, 76, 960, 15);

        public static EncodingPreset For(Quality quality)
        {
            switch (quality)
            {
                case Quality.Small: return small;
                case Quality.High: return high;
                default: return balanced;
            }
        }
        // Media Foundation requires a nominal bitrate in the output type even in quality mode.
        public int NominalBitrate(Size size)
        { return Math.Max(minimumRate, Math.Min(maximumRate, (int)(size.Width * size.Height * bitsPerPixel))); }
        public int FrameRate(bool gif, bool video60Fps)
        { return gif ? GifFps : (video60Fps ? 60 : VideoFps); }
        public string Description(bool gif, bool video60Fps)
        {
            string detail = (gif ? GifEdge : VideoEdge) + " px long edge  ·  " + FrameRate(gif, video60Fps) + " fps";
            return gif ? detail : detail + "  ·  adaptive H.264";
        }
    }

    sealed class Settings : BeanForm
    {
        readonly Preferences prefs;
        readonly ComboBox video, gif, gifColors, optimization, audio, output;
        readonly Label outputHint;
        readonly CheckBox quick, video60Fps, gifDither, openFolderAfterSave;
        readonly TextBox recordingFolder;
        readonly NumericUpDown countdown;
        readonly CheckBox countdownSound;
        readonly Button updates;
        readonly ComboBox modifiers, captureKey;
        readonly Func<Keys, bool> setShortcut;

        public Settings(Preferences prefs, Func<Keys, bool> setShortcut = null)
        {
            this.prefs = prefs; this.setShortcut = setShortcut;
            Text = "Bean settings"; TopMost = true; StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
            ClientSize = new Size(Px(444), Px(471));
            var tabs = new TabControl { Bounds = Box(12, 12, 420, 401), AccessibleName = "Settings categories",
                SizeMode = TabSizeMode.Fixed, ItemSize = new Size(Px(135), Px(34)), DrawMode = TabDrawMode.OwnerDrawFixed };
            tabs.DrawItem += DrawTab;
            Controls.Add(tabs);
            var mp4 = new TabPage("MP4") { BackColor = Ink };
            var animation = new TabPage("GIF") { BackColor = Ink };
            var general = new TabPage("General") { BackColor = Ink };
            tabs.TabPages.AddRange(new TabPage[] { mp4, animation, general });

            video60Fps = new CheckBox { Text = "Record at 60 fps", Checked = prefs.Video60Fps,
                Bounds = Box(16, 76, 380, 27), ForeColor = Paper };
            video = QualityChoice(mp4, "MP4 quality", prefs.VideoQuality, false);
            mp4.Controls.Add(video60Fps);
            audio = Choice(mp4, "Audio", "MP4 audio", 119, new object[] { "Off", "Compact · 96 kbps", "Balanced · 128 kbps", "High · 192 kbps" });
            audio.SelectedIndex = (int)prefs.Audio;
            Caption(mp4, "Playback device", Box(16, 166, 250, 28), 15, true);
            output = new ComboBox { Bounds = Box(16, 199, 380, 29), DropDownStyle = ComboBoxStyle.DropDownList,
                AccessibleName = "Playback device", DropDownWidth = Px(460) };
            mp4.Controls.Add(output);
            outputHint = Caption(mp4, "", Box(16, 233, 380, 50), 13, false);
            outputHint.TextAlign = ContentAlignment.TopLeft;
            output.SelectedIndexChanged += delegate { ShowOutputHint(); };
            audio.SelectedIndexChanged += delegate { ShowOutputHint(); };
            LoadOutputs(prefs.AudioDeviceId, prefs.AudioDeviceName);
            ActionButton(mp4, "Refresh", Box(312, 162, 84, 29), delegate
            {
                var choice = (PlaybackDevice)output.SelectedItem;
                LoadOutputs(choice.Id, choice.Name);
            }, "Refresh playback devices");

            gif = QualityChoice(animation, "GIF quality", prefs.GifQuality, true);
            gifColors = Choice(animation, "Colours", "GIF colours", 76, new object[] { 64, 128, 256 });
            gifColors.SelectedItem = prefs.GifColors;
            gifDither = new CheckBox { Text = "Dither gradients", Checked = prefs.GifDither,
                Bounds = Box(16, 108, 380, 27), ForeColor = Paper };
            animation.Controls.Add(gifDither);
            optimization = Choice(animation, "Optimization", "GIF optimization", 145, new object[] { "Full detail", "Light", "Balanced", "Strong", "Smallest" });
            var hint = Caption(animation, "", Box(16, 174, 380, 27), 13, false);
            hint.ForeColor = Muted;
            string[] hints = { "Keep every colour difference after palette encoding.", "Keep fine texture with gentle compression.", "Balance colour detail and upload size.", "Trade subtle colour differences for smaller files.", "Smooth low-contrast textures for the smallest uploads." };
            optimization.SelectedIndexChanged += delegate { hint.Text = hints[optimization.SelectedIndex]; };
            optimization.SelectedIndex = (int)prefs.Optimization;

            quick = new CheckBox { Text = "Quick capture on open", Checked = prefs.QuickCapture,
                Bounds = Box(16, 16, 380, 27), ForeColor = Paper };
            general.Controls.Add(quick);
            Caption(general, "Drag to choose an area. Esc cancels selection.", Box(16, 43, 380, 24), 13, false).ForeColor = Muted;
            Caption(general, "Capture shortcut", Box(16, 78, 126, 29), 15, true);
            modifiers = ShortcutChoice(general, "Shortcut modifiers", Box(144, 78, 132, 29));
            foreach (Keys value in CaptureShortcut.ModifierChoices) modifiers.Items.Add(value);
            captureKey = ShortcutChoice(general, "Shortcut key", Box(282, 78, 55, 29));
            for (int k = 1; k < 256; k++) if (CaptureShortcut.IsKey((Keys)k)) captureKey.Items.Add((Keys)k);
            SelectShortcut(prefs.Shortcut);
            ActionButton(general, "Default", Box(343, 77, 60, 29), delegate { SelectShortcut(CaptureShortcut.Default); }, "Restore Ctrl+Alt+B");
            Caption(general, "Recording folder", Box(16, 118, 380, 24), 15, true);
            recordingFolder = new TextBox { Bounds = Box(16, 147, 298, 27), ReadOnly = true,
                Text = prefs.Folder, AccessibleName = "Recording folder" };
            general.Controls.Add(recordingFolder);
            ActionButton(general, "Browse…", Box(322, 144, 81, 31), delegate
            {
                string selected = ChooseRecordingFolder(recordingFolder.Text);
                if (selected != null) recordingFolder.Text = selected;
            }, "Choose recording folder");
            openFolderAfterSave = new CheckBox { Text = "Open folder after saving a recording", Checked = prefs.OpenFolderAfterSave,
                Bounds = Box(16, 183, 388, 28), ForeColor = Paper };
            general.Controls.Add(openFolderAfterSave);
            Caption(general, "Start countdown", Box(16, 218, 147, 29), 15, true);
            countdown = new NumericUpDown { Bounds = Box(166, 220, 58, 28), Minimum = 0,
                Maximum = Preferences.MaxCountdownSeconds, Value = prefs.CountdownSeconds, AccessibleName = "Start countdown in seconds" };
            general.Controls.Add(countdown);
            Caption(general, "seconds (0 = off)", Box(234, 218, 164, 29), 13, false).ForeColor = Muted;
            countdownSound = new CheckBox { Text = "Play countdown ticks", Checked = prefs.CountdownSound,
                Bounds = Box(16, 247, 380, 26), ForeColor = Paper, Enabled = countdown.Value > 0 };
            countdown.ValueChanged += delegate { countdownSound.Enabled = countdown.Value > 0; };
            general.Controls.Add(countdownSound);
            Caption(general, App.DisplayName, Box(16, 288, 204, 26), 15, true);
            string copyright = System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(Settings).Assembly.Location).LegalCopyright;
            Caption(general, copyright, Box(16, 316, 210, 23), 13, false).ForeColor = Muted;
            updates = ActionButton(general, "Check for updates", Box(240, 302, 155, 32), CheckUpdates, "Check GitHub for a newer Bean installer");

            tabs.SelectedTab = prefs.Gif ? animation : mp4;
            var cancel = ActionButton(this, "Cancel", Box(242, 425, 86, 34), Close, "Cancel changes");
            CancelButton = cancel;
            var save = ActionButton(this, "Save", Box(338, 425, 94, 34), SaveChoices, "Save settings");
            Accent(save, true); AcceptButton = save;
        }

        void LoadOutputs(string id, string name)
        {
            var devices = PlaybackDevice.Options(id, name);
            output.BeginUpdate();
            try
            {
                output.Items.Clear();
                foreach (var device in devices) output.Items.Add(device);
                output.SelectedIndex = Math.Max(0, devices.FindIndex(d => d.Id == id));
            }
            finally { output.EndUpdate(); }
        }

        void ShowOutputHint()
        {
            var device = output.SelectedItem as PlaybackDevice;
            if (device == null) return;
            outputHint.ForeColor = device.Available ? Muted : Color.Khaki;
            outputHint.Text = audio.SelectedIndex == 0 ? "Audio is off. Choose an audio quality to record sound." :
                !device.Available ? "This output is unavailable. Reconnect it and click Refresh or choose another playback device." :
                "Choose the output your app plays through. This only affects Bean and leaves Windows settings unchanged.";
        }

        ComboBox ShortcutChoice(Control page, string name, Rectangle bounds)
        {
            var choice = new ComboBox { Bounds = bounds, DropDownStyle = ComboBoxStyle.DropDownList,
                FormattingEnabled = true, AccessibleName = name };
            choice.Format += delegate(object sender, ListControlConvertEventArgs e) { e.Value = CaptureShortcut.Label((Keys)e.ListItem); };
            page.Controls.Add(choice); return choice;
        }

        void SelectShortcut(Keys chord)
        {
            modifiers.SelectedItem = chord & Keys.Modifiers;
            captureKey.SelectedItem = chord & Keys.KeyCode;
        }

        void DrawTab(object sender, DrawItemEventArgs e)
        {
            var tabs = (TabControl)sender;
            bool selected = e.Index == tabs.SelectedIndex;
            Color background = selected ? Leaf : Soft, text = selected ? Ink : Paper;
            using (var brush = new SolidBrush(background)) e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, tabs.Font, e.Bounds, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if ((e.State & DrawItemState.Focus) != 0)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(e.Bounds, -3, -3), text, background);
        }

        ComboBox Choice(Control page, string label, string accessibleName, int y, object[] options)
        {
            Caption(page, label, Box(16, y, 112, 29), 15, true);
            var combo = new ComboBox { Bounds = Box(140, y, 256, 30), DropDownStyle = ComboBoxStyle.DropDownList,
                AccessibleName = accessibleName };
            combo.Items.AddRange(options);
            page.Controls.Add(combo);
            return combo;
        }

        ComboBox QualityChoice(Control page, string accessibleName, Quality initial, bool isGif)
        {
            var combo = Choice(page, "Quality", accessibleName, 16, new object[] { "Small file", "Balanced", "High quality" });
            var detail = Caption(page, "", Box(16, 46, 380, 26), 13, false);
            detail.ForeColor = Muted;
            EventHandler refresh = delegate { detail.Text = EncodingPreset.For((Quality)combo.SelectedIndex).Description(isGif, video60Fps.Checked); };
            combo.SelectedIndexChanged += refresh;
            if (!isGif) video60Fps.CheckedChanged += refresh;
            combo.SelectedIndex = (int)initial;
            return combo;
        }
        async void CheckUpdates()
        {
            updates.Enabled = false; updates.Text = "Checking…";
            try
            {
                Version latest = await Updates.Latest();
                if (IsDisposed || !Visible) return;
                if (latest > Updates.Installed)
                {
                    if (MessageBox.Show(this, "Bean " + latest + " is available. Download the Windows installer?",
                            "Bean update", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                        App.Open(Updates.InstallerUrl(latest));
                }
                else MessageBox.Show(this, "You have the latest version of Bean.", "Bean updates");
            }
            catch (Exception e)
            {
                if (!IsDisposed && Visible) MessageBox.Show(this, "Couldn’t check for updates. " + e.Message, "Bean updates");
            }
            finally { if (!updates.IsDisposed) { updates.Enabled = true; updates.Text = "Check for updates"; } }
        }
        void SaveChoices()
        {
            Keys chord = (Keys)modifiers.SelectedItem | (Keys)captureKey.SelectedItem;
            // Retry even an unchanged preference if it was busy at startup.
            if (setShortcut != null && !setShortcut(chord) && chord != prefs.Shortcut)
            {
                MessageBox.Show(this, CaptureShortcut.Label(chord) + " is unavailable. Choose another capture shortcut.",
                    "Bean shortcut", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            prefs.Shortcut = chord;
            prefs.VideoQuality = (Quality)video.SelectedIndex; prefs.GifQuality = (Quality)gif.SelectedIndex;
            prefs.GifColors = (int)gifColors.SelectedItem; prefs.GifDither = gifDither.Checked;
            prefs.Optimization = (GifOptimization)optimization.SelectedIndex;
            prefs.Audio = (AudioQuality)audio.SelectedIndex;
            var selected = (PlaybackDevice)output.SelectedItem;
            prefs.AudioDeviceId = selected.Id;
            prefs.AudioDeviceName = selected.Name;
            prefs.Video60Fps = video60Fps.Checked;
            prefs.CountdownSeconds = (int)countdown.Value;
            prefs.CountdownSound = countdownSound.Checked;
            prefs.Folder = recordingFolder.Text;
            prefs.OpenFolderAfterSave = openFolderAfterSave.Checked;
            prefs.QuickCapture = quick.Checked; prefs.Save(); DialogResult = DialogResult.OK;
        }
    }
}
