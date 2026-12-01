# Bean

Bean is a small Windows screen recorder. Open it, drag a rectangle around what you want to show, and release to start recording. Click **Finish** to save the clip. The name is a playful nod to the Cantonese word for image.

**[Download Bean.exe for Windows x64](https://github.com/Uncleared/Bean/releases/latest/download/Bean.exe)** · [All releases](https://github.com/Uncleared/Bean/releases)

The download is a standalone executable for Windows 10 version 2004 or later and Windows 11. It uses the H.264 encoder included with Windows. Windows N editions need the Media Feature Pack for MP4.

## Record a clip

1. Open **Bean.exe**. The selection bar shows the current output format.
2. Choose **MP4** or **GIF**. **Folder…** changes the save destination, which defaults to **Videos\Bean**. Bean remembers both choices.
3. Drag across the area you want. Release the mouse button to start. A thin green outline marks the recording.
4. Use **Pause** and **Resume** as needed. **✓ Finish** saves the clip. The **×** asks before discarding it.
5. Choose **Play clip**, **Open folder**, or **Record again**.

| Control | Shortcut |
| --- | --- |
| Choose MP4 or GIF while selecting | M or G |
| Record the display under the pointer | Ctrl+A while selecting |
| Cancel the selection | Esc |
| Pause or resume during recording | Ctrl+Shift+Space |
| Finish and save during recording | Ctrl+Shift+Enter |

The recording shortcuts work while another app has focus if Windows can register them. The Bean icon in the notification area also provides pause, finish, and discard controls.

## Output

| Format | Capture settings | Good for |
| --- | --- | --- |
| MP4 | H.264, up to 20 fps and 1280 pixels on the longest edge | Longer recordings, motion, and uploading |
| GIF | Looping animation, up to 10 fps and 640 pixels on the longest edge | Short demonstrations and changes in an interface |

Bean records the screen and pointer silently. It writes to disk as it records and imposes no duration cap. Recording requires an active Windows desktop and available storage. If free space drops below 32 MiB, Bean attempts to finish the current file. Pause time is excluded from the clip. Files stay in the selected folder until you choose to share them.

## Build and test

Run the following from the project directory in PowerShell on 64-bit Windows. The build uses the Windows .NET Framework 4.x compiler and creates `dist\Bean.exe`.

```powershell
.\build.ps1
.\tests\smoke.ps1
```

The smoke test briefly opens a moving red-and-blue test window, selects a region by dragging, pauses, resumes, and saves both formats under `test-output`. Use `.\tests\smoke.ps1 -Long` to extend the MP4 test past one minute.
