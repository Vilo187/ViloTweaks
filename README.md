# VILO Tweaks

Gaming tweaker and debloater for Windows 11. More than 100 settings for lower latency and steadier frame times, each with a plain explanation, an honest rating and a way back.

![Dashboard](docs/dashboard.png)

## Download

1. Get `ViloTweaks.zip` from the [latest release](../../releases/latest) and unzip the whole folder. Keep the `catalog` folder next to the exe.
2. Start `ViloTweaks.exe` and confirm the admin prompt. The file is not signed, so Windows may warn about an unknown publisher. If you prefer, [build it yourself](#build-it-yourself).
3. Press **Apply Safe** on the dashboard and confirm. A restore point is created first.
4. Restart the PC.

**Revert all** at the bottom left undoes it. No .NET installation is needed. Requirements: Windows 11, 64 bit.

> Tweaks change system settings. They are used at your own risk and without any warranty. Read the description before you switch something on, above all in the Advanced tab.

## What it does

### Dashboard

Overall status, the safe tweaks and the most important facts about the PC: processor, memory speed, Resizable BAR, BIOS version, refresh rate, USB ports of mouse and keyboard and more. "Worth a look" lists what you can improve in the BIOS or on the hardware.

**After a Windows update** the dashboard lists the tweaks that were switched off since you last opened the tool, with a button to restore them. The check runs when the tool starts, nothing runs in the background. It also notices changes made by other programs or in the Windows settings.

![Tweaks switched off by an update, with sample data](docs/reset.png)

**Apply Safe** only turns on settings that suit almost every gaming PC and can be switched off again. Security, installed apps and the network connection are not touched.

### Tweaks

![Tweaks](docs/tweaks.png)

| Tab | Content |
|---|---|
| Gaming | Background load, power plan, timer resolution, settings for CS2 and other games |
| System | Windows core, storage, updates, security |
| Input | Mouse, keyboard, USB, sound latency |
| LAN | Network adapter and Windows networking |
| Debloat | Services, scheduled tasks, startup programs, preinstalled apps, cleanup |
| Privacy | Telemetry, ads and tracking |
| Visuals | Explorer, taskbar and effects |
| Hardware | Checks only, nothing is changed |
| Overview | Startup apps, background programs and services, live |
| Advanced | Undocumented, risky or without proven effect. Hidden until you turn on **Show advanced** |

Every card shows:

- **How sure the effect is**: Proven, Situational, Info, Risky, Placebo or Not tested yet.
- **How much to expect**: from "No FPS effect" to High.
- **What it needs**: a restart, a sign out, a new start of the game, or nothing.

Flip the switches, then press **Apply**. **Select recommended** goes further than Apply Safe and also changes things you may notice. The **Restart** button next to the search groups the tweaks by what they need:

![Grouped by restart](docs/restart.png)

### Power plans

| Option | For | CPU settings |
|---|---|---|
| Ryzen X3D | 7800X3D, 9800X3D and similar, 6 or 8 cores | Cores never park |
| Ryzen without X3D | 7600, 9700X, 5900X and similar | Cores never park and hold the full clock |
| Ryzen X3D, two CCDs | 7950X3D, 9950X3D and similar, also 9900X and 9950X | As in the Balanced plan, core parking stays on |
| Intel | Desktop CPUs with and without E-cores | Cores never park and hold the full clock, Windows still picks P-cores and E-cores |

All four turn off power saving for USB, PCIe and SSD. Only the Ryzen X3D plan has run on a matching CPU so far. The others are marked "Not tested yet". **Select recommended** does not pick the plans for two CCDs and Intel, choose them yourself. With two CCDs, start a game and open Resource Monitor to check that half of the cores are parked. If they are not, go back to the Balanced plan of Windows.

#### Help test the plans

Do you have an Intel CPU, a Ryzen without X3D or a Ryzen with two CCDs? Then your numbers help to find out what these plans really do:

1. Run the **automatic test** three times with the plan you use now.
2. Pick the plan for your CPU, press **Apply** and run the test three times again.
3. [Open an issue](../../issues/new) with your CPU, the plan you used before and FPS, 1% low and input latency of all six runs. "It got slower" is just as useful.

### Benchmark

![Benchmark with sample data](docs/benchmark.png)

*The numbers in the screenshots are sample data.*

- **Automatic test**: a built-in scene that loads the PC in a similar way to CS2, for about 45 seconds. You do not have to play or start a game.
- **In my game**: measures two minutes of your own game with PresentMon by Intel. Nothing is injected into the game. The game is found by itself, or you pick it from the running programs. **Stop and save** ends the recording earlier and keeps the result, from 10 seconds of play on.
- **History**: every run is kept with the tweaks that were active. Mark one run as baseline with the star and click any other run to compare FPS, 1% lows, frame times and latency. Small differences within the normal variation are shown as "no clear change".
- **What limits the FPS**: how long the CPU and the graphics card work on each frame, and which of the two sets the pace, compared with your baseline.

![What limits the FPS, with sample data](docs/benchmark-limit.png)

How reliable the automatic test is: in eight full screen runs on one PC without a relevant change, FPS stayed within 0.5%, the 1% low within 5%, input latency within 3% and the slowest frames within 27%. Trust a difference only if a second run confirms it. The latency is measured from an input event in Windows until the frame is handed to the graphics card. Mouse, USB, graphics card and monitor are not part of it, so it is lower than the full click-to-photon latency.

### Game mode

The switch at the top right clears the background while you play. It never changes start types or settings, so **Off** or a restart brings the desktop and all services back.

- **On**: stops services such as search, telemetry, updates and notifications, closes idle helpers, raises running games and lowers chat and browsers.
- **Services**: stops many more services and closes the Radeon overlay and recording and idle helpers. Radeon Software and its tuning stay. Mullvad VPN is stopped only while disconnected. Your other programs, desktop and taskbar stay.
- **Extreme**: stops the same services and also closes browsers and the desktop with taskbar. The full list is shown first. Without the desktop, Ctrl+Shift+Esc opens Task Manager, where you can run `explorer`.

Turn it on after starting your game if you want the game to get high priority.

## What it does not do

- It does not turn off Defender, UAC, the firewall or Windows Update. One optional tweak excludes your game folders from the Defender real-time scan, and another turns off core isolation (VBS). Both say what you give up and are not part of Apply Safe.
- It does not collect or send any data.
- Removed apps and cleanups cannot be undone by the tool. Everything else can be switched back.

## Where it stores things

| Path | Content |
|---|---|
| `C:\ProgramData\ViloTweaks` | Backup of old values, list of active tweaks, settings, log |
| `C:\Tools\ViloTweaks` | Helpers for timer resolution and audio latency, only if you turn those tweaks on |
| `%LOCALAPPDATA%\ViloTweaks` | Benchmark history |

To remove the tool, press **Revert all**, restart and delete these folders and the unzipped folder.

## Build it yourself

You need Windows 11 (64 bit) and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Visual Studio is not required.

```powershell
git clone https://github.com/Vilo187/ViloTweaks.git
cd ViloTweaks
powershell -ExecutionPolicy Bypass -File build.ps1
```

The script builds the small timer program, publishes the app as a single file and writes `dist\ViloTweaks.zip`, the same content as in the release.

To check a build without changing any tweak, run the self-test and open the result:

```powershell
Start-Process publish\ViloTweaks.exe '--no-elevate --selftest' -Wait
notepad $env:TEMP\ViloTweaks-selftest.txt
```

`--no-elevate` starts the tool in read-only mode without the admin prompt.

### Project layout

| Path | Content |
|---|---|
| `catalog/tweaks.json` | All tabs and tweaks: texts, ratings, registry values and services |
| `catalog/scripts` | PowerShell blocks for tweaks that need more than a registry value |
| `catalog/power` | Settings of the power plans |
| `catalog/tools` | PresentMon |
| `timer` | ViloTimer, holds the timer resolution |
| `*.cs`, `*.xaml` | The app (WPF) |

To add a registry tweak, copy an entry in `catalog/tweaks.json` and change it, no code is needed. A script tweak defines `Test-Tweak`, `Set-Tweak` and `Undo-Tweak`, see the notes at the top of `catalog/scripts/_common.ps1`.

## Credits

- [PresentMon](https://github.com/GameTechDev/PresentMon) by Intel (MIT license) is included unchanged. Its license is next to the program.
- [LowAudioLatency](https://github.com/spddl/LowAudioLatency) by spddl: the idea behind the small audio buffer.
- [QuakedK](https://github.com/QuakedK): the GPL-3.0 tweak scripts served as a reference for several setting and service lists.
- [TimerResolution](https://github.com/valleyofdoom/TimerResolution) by valleyofdoom: background on timer resolution in Windows.

## License

[GPL-3.0](LICENSE). PresentMon keeps its own MIT license.