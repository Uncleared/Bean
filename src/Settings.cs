using System;
using System.Drawing;
using System.Windows.Forms;

namespace Bean
{
    enum Quality { Small, Balanced, High }

    sealed class EncodingPreset
    {
        public readonly int VideoEdge, VideoFps, GifEdge, GifFps;
        readonly int minimumRate, maximumRate;
        readonly double bitsPerPixel;

        EncodingPreset(int videoEdge, int videoFps, int minRate, int maxRate, double bits, int gifEdge, int gifFps)
        {
            VideoEdge = videoEdge; VideoFps = videoFps; minimumRate = minRate;
            maximumRate = maxRate; bitsPerPixel = bits; GifEdge = gifEdge; GifFps = gifFps;
        }
        static readonly EncodingPreset small = new EncodingPreset(854, 15, 90000, 700000, 1.4, 480, 8);
        static readonly EncodingPreset balanced = new EncodingPreset(1280, 20, 180000, 1800000, 2, 640, 10);
        static readonly EncodingPreset high = new EncodingPreset(1920, 30, 350000, 5500000, 3.2, 960, 15);

        public static EncodingPreset For(Quality quality)
        {
            switch (quality)
            {
                case Quality.Small: return small;
                case Quality.High: return high;
                default: return balanced;
            }
        }
        public int Bitrate(Size size)
        { return Math.Max(minimumRate, Math.Min(maximumRate, (int)(size.Width * size.Height * bitsPerPixel))); }
        public int FrameRate(bool gif, bool video60Fps)
        { return gif ? GifFps : (video60Fps ? 60 : VideoFps); }
        public string Description(bool gif, bool video60Fps)
        {
            string detail = (gif ? GifEdge : VideoEdge) + " px long edge  ·  " + FrameRate(gif, video60Fps) + " fps";
            return gif ? detail : detail + "  ·  up to " + (maximumRate / 1000000.0).ToString("0.##") + " Mbps";
        }
    }

    sealed class Settings : BeanForm
    {
        readonly Preferences prefs;
        readonly ComboBox video, gif, gifColors, optimization, audio;
        readonly CheckBox quick, video60Fps, gifDither;

        public Settings(Preferences prefs)
        {
            this.prefs = prefs;
            Text = "Bean settings"; TopMost = true; StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
            ClientSize = new Size(Px(420), Px(522));
            video60Fps = new CheckBox { Text = "Record MP4 at 60 fps", Checked = prefs.Video60Fps,
                Bounds = Box(16, 70, 388, 27), ForeColor = Paper };
            Controls.Add(video60Fps);
            Caption(this, "MP4 audio", Box(16, 108, 118, 31), 15, true);
            audio = new ComboBox { Bounds = Box(140, 108, 264, 30), DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "MP4 audio" };
            audio.Items.AddRange(new object[] { "Off", "Compact · 96 kbps", "Balanced · 128 kbps", "High · 192 kbps" });
            audio.SelectedIndex = (int)prefs.Audio;
            Controls.Add(audio);
            Caption(this, "Records sound from your Windows playback device.", Box(16, 138, 388, 23), 13, false).ForeColor = Muted;
            video = QualityChoice("MP4 quality", 12, prefs.VideoQuality, false);
            gif = QualityChoice("GIF quality", 164, prefs.GifQuality, true);
            Caption(this, "GIF colours", Box(16, 227, 115, 31), 15, true);
            gifColors = new ComboBox { Bounds = Box(140, 227, 264, 30), DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "GIF colours" };
            gifColors.Items.AddRange(new object[] { 64, 128, 256 });
            gifColors.SelectedItem = prefs.GifColors; Controls.Add(gifColors);
            gifDither = new CheckBox { Text = "Dither GIF gradients", Checked = prefs.GifDither, Bounds = Box(16, 261, 388, 30), ForeColor = Paper };
            Controls.Add(gifDither);
            Caption(this, "Optimization", Box(16, 296, 118, 31), 15, true);
            optimization = new ComboBox { Bounds = Box(140, 296, 264, 30), DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "GIF optimization" };
            optimization.Items.AddRange(new object[] { "Full detail", "Light", "Balanced", "Strong", "Smallest" });
            optimization.SelectedIndex = (int)prefs.Optimization;
            Controls.Add(optimization);
            var hint = Caption(this, "", Box(16, 324, 388, 27), 13, false);
            hint.ForeColor = Muted;
            string[] hints = { "Keep every colour difference after palette encoding.", "Keep fine texture with gentle compression.", "Balance colour detail and upload size.", "Trade subtle colour differences for smaller files.", "Smooth low-contrast textures for the smallest uploads." };
            optimization.SelectedIndexChanged += delegate { hint.Text = hints[optimization.SelectedIndex]; };
            hint.Text = hints[optimization.SelectedIndex];
            quick = new CheckBox { Text = "Quick capture on open", Checked = prefs.QuickCapture,
                Bounds = Box(16, 362, 385, 26), ForeColor = Paper };
            Controls.Add(quick);
            Caption(this, "Drag to record immediately. Esc returns to the panel.", Box(16, 388, 390, 24), 13, false).ForeColor = Muted;
            var updates = ActionButton(this, "Check for updates", Box(16, 429, 155, 32), CheckUpdates, "Check GitHub for a newer Bean installer");
            updates.Name = "updates";
            Caption(this, App.DisplayName, Box(183, 422, 221, 22), 14, true);
            string copyright = System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(Settings).Assembly.Location).LegalCopyright;
            Caption(this, copyright, Box(183, 444, 221, 24), 13, false).ForeColor = Muted;
            var cancel = ActionButton(this, "Cancel", Box(216, 476, 86, 34), Close, "Cancel changes");
            CancelButton = cancel;
            var save = ActionButton(this, "Save", Box(310, 476, 94, 34), SaveChoices, "Save settings");
            Accent(save, true); AcceptButton = save;
        }
        ComboBox QualityChoice(string label, int y, Quality initial, bool isGif)
        {
            Caption(this, label, Box(16, y, 111, 31), 15, true);
            var combo = new ComboBox { Bounds = Box(140, y, 264, 30), DropDownStyle = ComboBoxStyle.DropDownList,
                AccessibleName = label };
            combo.Items.AddRange(new object[] { "Small file", "Balanced", "High quality" });
            Controls.Add(combo);
            var detail = Caption(this, "", Box(16, y + 30, 388, 27), 13, false);
            detail.ForeColor = Muted;
            EventHandler refresh = delegate { detail.Text = EncodingPreset.For((Quality)combo.SelectedIndex).Description(isGif, video60Fps.Checked); };
            combo.SelectedIndexChanged += refresh;
            if (!isGif) video60Fps.CheckedChanged += refresh;
            combo.SelectedIndex = (int)initial;
            return combo;
        }
        async void CheckUpdates()
        {
            var button = (Button)Controls["updates"];
            button.Enabled = false; button.Text = "Checking…";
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
            finally { if (!button.IsDisposed) { button.Enabled = true; button.Text = "Check for updates"; } }
        }
        void SaveChoices()
        {
            prefs.VideoQuality = (Quality)video.SelectedIndex; prefs.GifQuality = (Quality)gif.SelectedIndex;
            prefs.GifColors = (int)gifColors.SelectedItem; prefs.GifDither = gifDither.Checked;
            prefs.Optimization = (GifOptimization)optimization.SelectedIndex;
            prefs.Audio = (AudioQuality)audio.SelectedIndex;
            prefs.Video60Fps = video60Fps.Checked;
            prefs.QuickCapture = quick.Checked; prefs.Save(); DialogResult = DialogResult.OK;
        }
    }
}
