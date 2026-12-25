FIZZ
A minimal in-game performance overlay for Windows.
https://github.com/iiiPingo/Fizz

NEW IN 2.2.1
------------
  - Fizz no longer holds up restarting or shutting down Windows, also when it runs as admin.
  - Removed the part that waited for Minibar's "Apply theme to all apps". Your theme and
    accent stay as they are.

NEW IN 2.2.0
------------
  - Benchmark runs: press Ctrl+Alt+B in a game to start recording and again to stop. The
    overlay shows average FPS, 1% low and the change from your last run of that game, and the
    Sessions page compares the two.
  - New stats, off until you turn them on: frame-to-screen latency, click-to-screen latency,
    and Real FPS (without generated frames) next to FPS.

NEW IN 2.1.1
------------
  - Fizz can now share its CPU and GPU temperature and load readings with other local apps on
    your PC, read-only, and only while it is sampling. Nothing is shared when the overlay is
    off, and nothing leaves your PC. Fizz itself behaves the same with or without a reader.

NEW IN 2.1.0
------------
  - New look for the settings window and dialogs: a darker gradient background, soft cards and
    brighter accents. The overlay itself is unchanged.

NEW IN 2.0.4
------------
  - New "Show in screen shares" switch on the Overlay page, on by default. Share your full
    screen to show the overlay; sharing only a game window never includes it. Turn it off and
    Discord, OBS, screenshots and other captures don't see the overlay; you still do.
    (Hiding needs Windows 10 version 2004 or later.)

NEW IN 2.0.3
------------
  - New Minimal preset: FPS, GPU and CPU temperature and load, VRAM and RAM in a small card.
    If your Minimal preset was never changed, it gets the new look.
  - Overlay text sits in the middle of its outline.
  - The tray menu opens with a short fade, and its edges, arrows and header no longer get cut off.
  - The Move overlay sentence lines up with its button, and the Look and feel hints have more room.
  - The README and taskbar use the new logo.

NEW IN 2.0.2
------------
  - Fixed a crash and red X boxes after changing the theme or accent colour.
  - Session tracking is now on by default (turn it off on the Sessions page).
  - The Sessions page shows which game Fizz is monitoring right now. If your game isn't
    detected, one click tracks the app in front, or pick it from the running apps.
  - The tray menu shows the monitored game too.
  - The app, window and tray use the new borderless logo everywhere.
  - Side menu tooltips appear next to the right item.

NEW IN 2.0.1
------------
  - The OLED, Dark and Light theme cards show again on the Appearance page.

NEW IN 2.0.0
------------
Settings window
  - Fresh look: flat matte cards, smooth animations, a side menu you can collapse to icons.
  - OLED is the default theme. Dark and Light are on the Appearance page.
  - Resize or maximize the window. Fizz remembers its size and place.
  - UI zoom from 80% to 150%: Ctrl+= and Ctrl+- (or Ctrl+wheel), Ctrl+0 resets. Also on the Appearance page.
  - New Shortcuts page for the hotkeys, with "Reset all shortcuts".
  - Pick an accent colour for the app, or make your own in the colour picker.
  - Live overlay preview on the Overlay page.
  - "Move overlay": drag the overlay anywhere on the screen. It stays click-through in games.
  - Click a shortcut box and press the keys to set it. Esc cancels, Backspace clears.
  - Reorder stats on the Stats page. "Reset order" puts them back.
  - "Add running app..." picks a game straight from what's open.
  - New Sensors page: shows if CPU temps (PawnIO) and FPS (PresentMon) work, with one-click fixes.
  - Sharper on high-DPI and mixed-DPI setups.

Overlay
  - New stat: 0.1% low FPS.
  - Frametime graph under the stats (off by default).
  - Temperature warnings: CPU turns amber at 85°C and red at 95°C, GPU at 80°C and 90°C (off by default).
  - Ignore list: the overlay never shows while these apps are in front (Games page).
  - Per-game layout: Compact (one small row of FPS stats) or Full.
  - Frosted pill backdrop (off by default).

Sessions (off by default)
  - Turn on "Track game sessions" on the Sessions page.
  - A session starts after a game has been in front for a minute and ends a minute after you leave it.
  - See average FPS, 1% low, temps and smoothness, plus an FPS and temps chart.
  - Compare with your last session of the same game under "Advanced details".
  - Copy the summary as an image, or export a diagnostic zip (your user name and paths are removed).
  - Fizz keeps the last 25 sessions.

Updates
  - "Check for updates" on the Advanced page shows what's new and can update Fizz in place.
  - Automatic daily check is off by default.
  - If an update fails, Fizz puts the old files back.

Under the hood
  - Settings save safely (never half-written), even if another program has the file open.
  - Fizz restarts itself after a crash, and stops trying if it keeps crashing.
  - Stats show "--" instead of frozen numbers if a sensor hangs.
  - Still 100% hook-free: nothing is injected into games.

HOTKEYS
-------
  Ctrl+Alt+F  show / hide
  Ctrl+Alt+L  switch layout
  Ctrl+Alt+P  next preset
  Change them on the Shortcuts page.

SETUP
-----
1. Install the PawnIO driver from https://pawnio.eu so Fizz can read CPU temperature.
2. Unzip Fizz and run Fizz.exe. Accept the UAC prompt once.
3. Run games in borderless mode for the best results.

Settings live in %APPDATA%\Fizz\settings.json.
Close Fizz from the tray icon, or run "Fizz.exe --exit".
