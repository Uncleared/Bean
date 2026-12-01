# Bean

Bean is a small Windows screen recorder. Bean opens as a small, movable panel above your other windows. Choose an area, arrange your screen, and press **Start** when you want the clip to begin. Click **Finish** to save the clip. The name is a playful nod to the Cantonese word for image.

**[Download Bean.exe for Windows x64](https://github.com/Uncleared/Bean/releases/latest/download/Bean.exe)** · [All releases](https://github.com/Uncleared/Bean/releases)

The download is a standalone executable for Windows 10 version 2004 or later and Windows 11. It uses the H.264 encoder included with Windows. Windows N editions need the Media Feature Pack for MP4.

## Record a clip

1. Open **Bean.exe**. The panel opens near the upper-right corner of your display. Drag its title bar to move it.
2. Click **Record** or press **Ctrl+Alt+B** from another app while Bean is running.
3. Choose **MP4** or **GIF**, then drag around the area you want. **Folder…** changes the destination (initially **Videos\Bean**).
4. The outline and **Area ready** bar stay on your live desktop. Arrange your windows. Click **Start**, or press **Ctrl+Alt+B** again, to begin recording. **Esc** clears the marquee and returns to the floating panel. Click **Record** or press **Ctrl+Alt+B** whenever you want to select again.
5. Use **Pause**, **Resume**, and **✓ Finish** during recording. The launcher then offers **Play last clip**, **Open folder**, and **Record**.

| Action | Shortcut |
| --- | --- |
| Select an area from the launcher or another app | Ctrl+Alt+B |
| Choose MP4 or GIF in the picker | M or G |
| Select the display under the pointer | Ctrl+A in the picker |
| Start recording the selected area | Ctrl+Alt+B globally, or Enter on the ready bar |
| Cancel picking or cancel the ready area | Esc, including while working in another app when Windows grants the shortcut |
| Pause or resume during recording | Ctrl+Shift+Space |
| Finish and save during recording | Ctrl+Shift+Enter |

Bean releases Esc as soon as you cancel or start recording. Close the launcher to quit. Opening Bean again brings the existing window back. If another app owns Ctrl+Alt+B, the launcher shows that the shortcut is unavailable and the buttons remain available.

## Windows download notice

Bean is unsigned. Windows SmartScreen may show **Windows protected your PC** and **Unknown publisher** for the GitHub download. The release includes a SHA-256 checksum for verifying the downloaded bytes. A publicly trusted code-signing identity would let Windows display a verified publisher. Freshly signed releases can still show a reputation warning. [Microsoft’s SmartScreen guidance](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)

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

The smoke test briefly opens a moving red-and-blue test window, checks the idle launcher and capture shortcut, cancels a prepared area, then starts, pauses, resumes, and saves both formats under `test-output`. Use `.\tests\smoke.ps1 -Long` to extend the MP4 test past one minute.
