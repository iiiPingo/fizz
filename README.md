<p align="center"><img src="docs/logo.png" width="96" alt="Fizz logo"></p>
<h1 align="center">Fizz</h1>
<p align="center">A minimal in-game performance overlay for Windows.</p>
<p align="center"><a href="../../releases/latest"><b>Download the latest release</b></a></p>

## Features
- FPS and 1% low, GPU/CPU temps and load, RAM, VRAM and present mode. Pick and reorder them.
- Click-through overlay window. Nothing is injected into games.
- Shows up when a game is in front and hides on the desktop.
- Hotkeys: **Ctrl+Alt+F** show/hide, **Ctrl+Alt+L** layout, **Ctrl+Alt+P** next preset.
- Per-game presets, session summary and optional CSV logs.
- Dark, OLED and Light themes for the settings window.

## Install
1. Install the **PawnIO** driver from [pawnio.eu](https://pawnio.eu) so Fizz can read CPU temperature.
2. Get Fizz from [Minibar](https://github.com/iiiPingo/minibar), or download the zip from [Releases](../../releases/latest), unzip it and run `Fizz.exe` (accept the UAC prompt once).

Run games in borderless mode. Some anti-cheats (e.g. FACEIT) may block PawnIO. Release notes are on the [Releases](../../releases) page.

## Build
C# WinForms, .NET Framework 4.8. `./build.sh` builds `out/Fizz.exe` with Mono's `mcs`. Tests are in `tests/`.

## Third-party
- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6 (MPL-2.0), in `lib/lhm096`
- [PresentMon](https://github.com/GameTechDev/PresentMon) 2.6.0 (MIT), bundled in the release
- [PawnIO](https://pawnio.eu) (GPL-2.0 driver, installed separately)
- [Outfit](https://github.com/Outfitio/Outfit-Fonts) font (SIL OFL 1.1), in `src/fonts`

## License
PolyForm Noncommercial 1.0.0: free for non-commercial use. See `LICENSE`. Third-party components keep their own licenses.
