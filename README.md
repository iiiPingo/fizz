<p align="center"><img src="docs/logo.png" width="96" alt="Fizz logo"></p>
<h1 align="center">Fizz</h1>
<p align="center">A minimal in-game performance overlay for Windows.</p>
<p align="center"><a href="../../releases/latest"><b>Download the latest release</b></a></p>

## Features
- FPS, 1% and 0.1% lows, frametime, GPU/CPU temps and load, RAM, VRAM and present mode. Pick and reorder them.
- Optional latency numbers: frame-to-screen, and click-to-screen (mouse click until the game's picture updates; it can't include the mouse or monitor hardware).
- Optional **Real FPS** next to FPS: the frames your game renders, without the ones frame generation adds (Intel XeSS-FG, AMD Fluid Motion Frames, and games with NVIDIA Reflex such as DLSS Frame Generation). Shows `--` when the game gives no way to tell.
- Click-through overlay window. Nothing is injected into games.
- Shows up when a game is in front and hides on the desktop.
- Drag the overlay anywhere with **Move overlay**, with a live preview in Settings.
- Optional frametime graph and temperature warnings.
- Per-game presets and layouts, plus an Ignore list.
- Optional session tracking with charts, compare and a diagnostic export.
- Benchmark runs: **Ctrl+Alt+B** starts and stops a recording, and Fizz compares it with your last run of that game.
- Sensor Health page with one-click fixes for CPU temps and FPS.
- Built-in update check (manual, or daily if you turn it on).
- Hotkeys: **Ctrl+Alt+F** show/hide, **Ctrl+Alt+L** layout, **Ctrl+Alt+P** next preset. Change them on the Shortcuts page.
- OLED (default), Dark and Light themes with your own accent colour.
- Resizable settings window with UI zoom from 80% to 150% (Ctrl+= / Ctrl+- / Ctrl+0).

Most new features start off (session tracking is on), and Fizz stays at 0% CPU when no game is running. See `docs/README.txt` for what's new in 2.0.

## Install
1. Install the **PawnIO** driver from [pawnio.eu](https://pawnio.eu) so Fizz can read CPU temperature.
2. Get Fizz from [Minibar](https://github.com/iiiPingo/minibar), or download the zip from [Releases](../../releases/latest), unzip it and run `Fizz.exe` (accept the UAC prompt once).

Run games in borderless mode. Some anti-cheats (e.g. FACEIT) may block PawnIO. Release notes are on the [Releases](../../releases) page.

## Build
C# WinForms, .NET Framework 4.8, no NuGet packages.
- `bash build.sh` builds `out/Fizz.exe` with Mono's `mcs`.
- Or `dotnet build src/Fizz.csproj` (Windows needs the .NET Framework 4.8 Developer Pack).
- Tests: `./tests/run.sh` (Mono) or `dotnet build tests/FizzTests/FizzTests.csproj`. Pick suites with `--filter FizzUiPolishTests` and list them with `--list`.

## Third-party
- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6 (MPL-2.0), in `lib/lhm096`
- [PresentMon](https://github.com/GameTechDev/PresentMon) 2.6.0 (MIT), bundled in the release
- [PawnIO](https://pawnio.eu) (GPL-2.0 driver, installed separately)
- [Outfit](https://github.com/Outfitio/Outfit-Fonts) font (SIL OFL 1.1), in `src/fonts`

## License
PolyForm Noncommercial 1.0.0: free for non-commercial use. See `LICENSE`. Third-party components keep their own licenses.
