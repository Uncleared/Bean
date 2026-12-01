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
        const int CaptureKey = 23;
        readonly Preferences prefs;
        readonly Label shortcut, message;
        readonly Button play;
        Form current;
        RecordBar bar;
        string lastFile;
        bool selecting;

        public Home(Preferences prefs)
        {
            this.prefs = prefs;
            Text = "Bean"; TopMost = true;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            ClientSize = new Size(Px(372), Px(88));
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(Math.Max(work.Left, work.Right - Width - Px(16)), work.Top + Px(16));
            var record = ActionButton(this, "Record", Box(10, 9, 105, 35), SelectRegion, "Choose an area to record (Ctrl+Alt+B)");
            Accent(record, true);
            shortcut = Caption(this, "Ctrl+Alt+B", Box(124, 8, 136, 36), 13, false);
            ActionButton(this, "Open folder", Box(262, 9, 100, 35), OpenFolder, "Open recordings folder");
            message = Caption(this, "Ready", Box(12, 49, 237, 30), 13, false);
            message.ForeColor = Leaf;
            play = ActionButton(this, "Play last clip", Box(262, 49, 100, 29),
                delegate { if (lastFile != null) App.Open(lastFile); }, "Play this session’s latest recording");
            play.Visible = false;
        }
        void OpenFolder()
        {
            try { Directory.CreateDirectory(prefs.Folder); App.Open(prefs.Folder); }
            catch (Exception e) { MessageBox.Show(this, e.Message, "Bean"); }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            bool ok = RegisterHotKey(Handle, CaptureKey, 0x4003, Keys.B);
            if (shortcut != null) shortcut.Text = ok ? "Ctrl+Alt+B" : "Shortcut unavailable";
            HotkeyAvailable = ok;
        }
        internal bool HotkeyAvailable { get; private set; }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            shortcut.Text = HotkeyAvailable ? "Ctrl+Alt+B" : "Shortcut unavailable";
        }
        protected override void OnHandleDestroyed(EventArgs e)
        { UnregisterHotKey(Handle, CaptureKey); base.OnHandleDestroyed(e); }
        internal void BringBack()
        {
            var target = current ?? this;
            if (!target.Visible) return;
            if (target.WindowState == FormWindowState.Minimized) target.WindowState = FormWindowState.Normal;
            target.Activate(); target.BringToFront();
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312 && m.WParam.ToInt32() == CaptureKey)
            {
                if (bar != null) bar.StartWhenReady();
                else if (!selecting) BeginInvoke((Action)SelectRegion);
                return;
            }
            base.WndProc(ref m);
        }
        void SelectRegion()
        {
            if (selecting) return;
            selecting = true;
            try
            {
                Hide(); DwmFlush();
                Rectangle region;
                using (var picker = new Picker(prefs))
                {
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
                        message.Text = bar.LowSpace ? "Saved • Disk almost full" : "Saved   ·   " + RecordBar.Clock(bar.Duration) + "   ·   " + Path.GetExtension(lastFile).TrimStart('.').ToUpperInvariant();
                    }
                }
            }
            finally
            {
                current = null; bar = null; selecting = false;
                WindowState = FormWindowState.Normal; Show(); Activate();
            }
        }
    }
}
