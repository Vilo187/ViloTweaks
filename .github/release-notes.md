Gaming tweaker and debloater for Windows 11.

**New in 1.2.1**

- "In my game" finds games more reliably, including CS2 and games that block other programs from reading them or hide the mouse pointer in an unusual way. If a game is still not found, pick it from the running programs.
- **Stop and save** ends a recording early and keeps the result. The history shows how many seconds each run has.
- While waiting, the benchmark shows which game it has found and when the recording starts.

**New in 1.2.0**

- After a Windows update the dashboard shows which tweaks were switched off, with a button to restore them. The list starts with the first start of this version.
- Four power plans to choose from: Ryzen without X3D, Ryzen X3D, Ryzen X3D with two CCDs (also for 9900X and 9950X), and Intel. The tool tells you which one fits your CPU. Only the X3D plan has run on a matching CPU so far, the others are marked "Not tested yet".
- On CPUs with two CCDs game mode no longer closes the Game Bar, because these CPUs need it to run games on the right cores.
- "What limits the FPS" compares the CPU and GPU times with your baseline.

**How to use**

1. Download `ViloTweaks.zip` below and unzip the whole folder.
2. Start `ViloTweaks.exe` and confirm the admin prompt. The file is not signed, so Windows may warn about an unknown publisher.
3. Press **Apply Safe** on the dashboard and restart the PC. **Revert all** undoes it.

No .NET installation is needed. Requires Windows 11, 64 bit. The ZIP is built by GitHub Actions from the sources of this tag.