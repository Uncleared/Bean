# Bean

Bean is a small Windows screen recorder. Open it, drag the area you want to show, and release to start recording. Clips save locally as MP4 or GIF. The name is a playful nod to the Cantonese word for image.

**[Install Bean for Windows x64](https://github.com/Uncleared/Bean/releases/latest/download/Bean-Setup.msi)** · [Portable EXE](https://github.com/Uncleared/Bean/releases/latest/download/Bean.exe) · [Releases](https://github.com/Uncleared/Bean/releases)

## Install and update

Run **Bean-Setup.msi** to install for your Windows account. Open Bean from the Start menu or desktop. In **Settings → General → Check for updates**, Bean checks its GitHub release and offers to open the newer installer in your browser. Run the downloaded MSI to upgrade in place. Preferences and recordings carry over. You can uninstall Bean from Windows Installed apps.

The installer adds Bean to your Windows account’s Startup folder. At sign-in Bean waits in the notification area. **Ctrl+Alt+B** opens the area picker from any app. Closing the floating panel with **×** keeps the shortcut available. Click the tray icon once or open Bean again from its pinned taskbar icon to show the panel, or right-click it and choose **Quit Bean** to stop the listener for this session. You can disable the sign-in entry under Windows **Settings → Apps → Startup**. The portable EXE also accepts `--background` for a hidden launch.

Bean supports 64-bit Windows 10 version 2004 or later and Windows 11. Windows N editions need the Media Feature Pack for MP4.

## Record a clip

1. Click **MP4** or **GIF** in the **Format** switch on the floating panel or area picker. A green checkmark marks your selection. You can also switch on the ready bar before pressing **Start** in panel-first mode. **Folder…** sets the save location (initially **Videos\Bean**).
2. Drag a rectangle. Use the **Countdown** checkbox on the floating panel or area picker to turn the delay on or off. Bean remembers your choice and the delay length. With the box checked, releasing the mouse starts the countdown (three seconds by default). The number appears over the selected area and on the recording bar, with a soft tick each second. Clear **Play countdown ticks** to mute it. Change the delay in **Settings → General → Start countdown** (0–60 seconds). Set it to **0** to record immediately. **Esc** or **Cancel** during the countdown cancels the capture without creating a file. **Esc** cancels selection. A capture started from the hidden listener returns to the background when cancelled or finished.
3. Click **Pause**, **Resume**, or **Finish**. With quick capture on, **Esc** during recording finishes and saves the clip. File Explorer opens the folder containing the saved clip. To change the destination for both formats, go to **Settings → General → Recording folder → Browse…** and click **Save**. Clear **Open folder after saving a recording** there to turn off automatic opening. Open the floating panel for **Open folder**, **Play last clip**, and **Record**.
4. Click **Record** or use the capture shortcut shown on the panel to select again.

Turn off **Settings → General → Quick capture on open** if you prefer to open at the panel, choose an area, and click **Start** after arranging your screen.

| Action | Shortcut |
| --- | --- |
| Select an area while Bean is running | Configurable, initially Ctrl+Alt+B |
| Choose MP4 or GIF in the picker | M or G |
| Select the display under the pointer | Ctrl+A in the picker |
| Cancel selection | Esc |
| Start the prepared area in panel-first mode | Capture shortcut globally, or Enter on the ready bar |
| Pause or resume during recording | Ctrl+Shift+Space |
| Finish and save | Ctrl+Shift+Enter, or Esc in quick capture |

Change the shortcut in **Settings → General → Capture shortcut**, then choose **Save**. **Default** restores Ctrl+Alt+B. If another application owns a new combination, Bean keeps your current binding. If your preferred shortcut is busy at startup, the Record button shows a temporary shortcut when one is available. Bean retries your preferred shortcut every three seconds, including while running in the background. The controls remain available on the picker and recording bar.

## Encoding quality

Open **Settings** on the picker or the floating panel. Settings opens on the current recording format. Use the **MP4** or **GIF** tab to edit that format and **General** for startup and updates. **Save** applies edits across all tabs. The pixel limit applies to the longest edge. Actual file size depends on the area and motion.

| Preset | H.264 MP4 | Animated GIF |
| --- | --- | --- |
| Small file | 854 px, 15 fps | 480 px, 8 fps |
| Balanced (default) | 1280 px, 20 fps | 640 px, 10 fps |
| High quality | 1920 px, 30 fps | 960 px, 15 fps |

MP4 uses quality-based H.264 High Profile. Fast action and hard cuts can use more bits to preserve detail. Quiet scenes use fewer bits, so file size varies with the footage.

GIF colours are chosen from the captured image. **Settings → GIF → Colours** sets the maximum local palette size to 64, 128, or 256. The default is **256**. **Dither gradients** is on by default to soften bands in shading. Turn it off for cleaner flat textures or less grain. Lower colour counts can reduce upload size.

**Settings → GIF → Optimization** controls how closely Bean reproduces the image after choosing a GIF palette. **Balanced** is the default. All five levels use the same selected colour budget, capture dimensions and target frame rate.

| GIF optimization | What to expect |
| --- | --- |
| Full detail | Preserve every palette index. Artwork that fits the palette keeps its exact colours. |
| Light | Preserve fine textures and most subtle colour changes. |
| Balanced | Compress slight changes and similar colours more aggressively for everyday sharing. |
| Strong | Gently smooth nearby pixels of similar colour and compress small colour changes. |
| Smallest | Use stronger local smoothing and colour compression. Thin high-contrast edges are protected during smoothing, but fine texture can soften. |

Bean crops each GIF update to the changed area and combines repeated frames while preserving their display time. For clustered changes over a static background, it compares a transparent update with a solid rectangle and writes the smaller one. The lossy levels can reuse similar colours in the GIF compression dictionary. Everything runs locally as you record.

Bean uses H.264 High Profile and requests CABAC compression to reduce MP4 size at the selected quality. Encoding busy scenes can use more CPU.

Enable **Settings → MP4 → Record at 60 fps** to use a 60 fps target with any MP4 quality preset. The preset still controls resolution and encoding quality. Actual capture speed depends on the selected area and available CPU. With the option off, Bean uses the frame rates in the table.

MP4 records the **Windows default** playback device at the start of each recording. If a game or browser plays through a different output, open **Settings → MP4 → Playback device**, select that output (for example, **Headphones (Oculus Virtual Audio Device)**) and choose **Save**. Use **Refresh** if you just connected your headset. Bean remembers the choice without changing Windows settings. Select **Windows default** to switch back.

When sound is enabled, the recording bar shows the audio level going into the MP4. **No signal** appears after three seconds of silence. If the selected device disconnects, Bean retries that same output and keeps recording video. If the entire recording was quiet, Bean shows **No sound detected** when it saves.

Press **Ctrl+Alt+B** and use **System audio** next to **Format** before dragging. Click **Muted** to restore your last MP4 audio quality or **Sound on** to mute. The same setting appears on the floating panel and on the ready bar in panel-first mode. **Settings → MP4 → Audio** offers **Compact (96 kbps, default)**, **Balanced (128 kbps)**, **High (192 kbps)** and **Off**. The enabled presets use stereo AAC. Pause and resume apply to sound and video together. GIF recordings are silent.

Bean writes to disk as it records and imposes no duration cap. Recording requires an active Windows desktop and available storage. If free space drops below 32 MiB, Bean attempts to finish the current file. Pause time is excluded from the clip. Files stay in the selected folder until you choose to share them.

## Windows download notice

The MSI and portable EXE are unsigned. Windows SmartScreen may show **Unknown publisher**. Each release includes a SHA-256 checksum for both downloads. [Microsoft’s SmartScreen guidance](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)

## Build and test

Run the following from the project directory in PowerShell on 64-bit Windows. The build uses the Windows .NET Framework 4.x compiler and creates `dist\Bean.exe`.

```powershell
.\build.ps1
.\build-installer.ps1
.\tests\smoke.ps1
```

To check picture quality immediately after a hard cut, run `.\tests\smoke.ps1 -Motion` with FFmpeg on PATH.

To verify playback capture on a PC with an active output device, run `.\tests\smoke.ps1 -Audio` with Python (including NumPy), FFmpeg and ffprobe on PATH. The test plays brief quiet tones and checks their presence before and after a pause.

The installer build uses the pinned WiX 3.14.1 tools and produces `dist\Bean-Setup.msi`.

The smoke test briefly opens a moving red-and-blue test window, checks the idle launcher and capture shortcut, cancels a prepared area, then starts, pauses, resumes, and saves both formats under `test-output`. Use `.\tests\smoke.ps1 -Long` to extend the MP4 test past one minute.

© 2026 Yuewei Zhang
