using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fizz.Tests
{
    /// <summary>
    /// UI polish: OLED default, UI zoom (clamp, steps, shortcuts, scale, fonts, saved value), window size and place
    /// (saved, restored, clamped onto a screen), the Shortcuts page, flat drawing (no gradients) and crisp inset math.
    /// Temp folders only; never touches %APPDATA%\Fizz, the registry or scheduled tasks. Run: --filter FizzUiPolishTests
    /// </summary>
    static class FizzUiPolishTests
    {
        static void Ok(bool c, string n) { T.Ok(c, "UiPolish: " + n); }
        static bool Near(float a, float b) { return Math.Abs(a - b) < 0.001f; }

        public static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "fizz-uipolish-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var mode = Theme.Mode;
            int zoom = Theme.UiZoom;
            try
            {
                OledDefault();
                ZoomMath();
                ZoomFonts();
                ZoomSaved(root);
                Placement();
                PlacementSaved(root);
                Pages();
                Inset();
                FlatCard();
                NoGradients();
                FontKept();
                TrackingMigration(root);
                MinimalLook(root);
                MenuOpen();
                CaptureSetting(root);
            }
            finally
            {
                Theme.SetMode(mode);
                Theme.SetZoom(zoom);
                try { Directory.Delete(root, true); } catch { }
            }
        }

        static void OledDefault()
        {
            var s = FizzSettings.CreateDefault();
            Ok(s.UiTheme == "OLED", "new settings use the OLED theme");
            Ok(Theme.ParseMode(null) == ThemeMode.Oled && Theme.ParseMode("") == ThemeMode.Oled && Theme.ParseMode("whatever") == ThemeMode.Oled, "unknown or missing theme means OLED");
            Ok(Theme.ParseMode("dark") == ThemeMode.Dark && Theme.ParseMode("Light") == ThemeMode.Light, "Dark and Light still parse");
            var oled = Palette.Oled;
            Ok(oled.Bg.ToArgb() == Color.Black.ToArgb() && oled.CanvasTop.ToArgb() == Color.Black.ToArgb() && oled.CanvasBottom.ToArgb() == Color.Black.ToArgb()
               && oled.NavShade.A == 0, "OLED canvas and side menu are pure black");
            Ok(oled.GCard.A > 0 && oled.GCard.A < oled.GControl.A && oled.GControl.A < oled.GControlHover.A && oled.Border.A < 255
               && oled.GCard.R == 255 && oled.GCard.G == 255 && oled.GCard.B == 255, "OLED glass gets lighter from card to control to hover");
        }

        static void ZoomMath()
        {
            Ok(Theme.ZoomMin == 80 && Theme.ZoomMax == 150 && Theme.ZoomStep == 10 && Theme.ZoomDefault == 100, "zoom range 80..150, steps of 10, default 100");
            Ok(Theme.ClampZoom(10) == 80 && Theme.ClampZoom(999) == 150 && Theme.ClampZoom(120) == 120, "zoom clamps to 80..150");
            Ok(Theme.StepZoom(100, 1) == 110 && Theme.StepZoom(100, -1) == 90, "one step in and out");
            Ok(Theme.StepZoom(150, 1) == 150 && Theme.StepZoom(80, -1) == 80, "steps stop at the ends");
            Ok(Theme.StepZoom(104, 1) == 110 && Theme.StepZoom(96, -1) == 90, "odd values snap to the 10% grid first");
            Ok(ZoomKeys.Apply(130, 0) == 100 && ZoomKeys.Apply(130, 1) == 140 && ZoomKeys.Apply(130, -1) == 120, "reset, in, out");

            Ok(ZoomKeys.Command(Keys.Control | Keys.Oemplus) == 1 && ZoomKeys.Command(Keys.Control | Keys.Add) == 1, "Ctrl+= and Ctrl+Add zoom in");
            Ok(ZoomKeys.Command(Keys.Control | Keys.Shift | Keys.Oemplus) == 1, "Ctrl+Shift+= (Ctrl++) zooms in");
            Ok(ZoomKeys.Command(Keys.Control | Keys.OemMinus) == -1 && ZoomKeys.Command(Keys.Control | Keys.Subtract) == -1, "Ctrl+- and Ctrl+Subtract zoom out");
            Ok(ZoomKeys.Command(Keys.Control | Keys.D0) == 0 && ZoomKeys.Command(Keys.Control | Keys.NumPad0) == 0, "Ctrl+0 and Ctrl+NumPad0 reset");
            Ok(ZoomKeys.Command(Keys.Oemplus) == null && ZoomKeys.Command(Keys.Control | Keys.Alt | Keys.Oemplus) == null
               && ZoomKeys.Command(Keys.Control | Keys.A) == null && ZoomKeys.Command(Keys.Control | Keys.Alt | Keys.D0) == null, "other keys are left alone (Ctrl+Alt stays free for hotkeys)");

            Ok(Near(Theme.EffectiveScale(1f, 100), 1f) && Near(Theme.EffectiveScale(1.5f, 120), 1.8f) && Near(Theme.EffectiveScale(1.25f, 80), 1f), "effective scale = monitor DPI x zoom");
            Ok(Near(Theme.EffectiveScale(1f, 400), 1.5f) && Near(Theme.EffectiveScale(2f, 0), 1.6f), "effective scale uses the clamped zoom");
        }

        static void ZoomFonts()
        {
            Theme.SetZoom(150);
            using (var f = Theme.Ui(10f)) Ok(Math.Abs(f.Size - 15f) < 0.01f, "fonts grow with the zoom (10 pt at 150% is 15 pt)");
            Theme.SetZoom(80);
            using (var f = Theme.UiSemi(10f)) Ok(Math.Abs(f.Size - 8f) < 0.01f, "and shrink (10 pt at 80% is 8 pt)");
            Theme.SetZoom(1000);
            Ok(Theme.UiZoom == 150 && Near(Theme.Zoom, 1.5f), "SetZoom clamps");
            Theme.SetZoom(Theme.ZoomDefault);
            Ok(Theme.UiZoom == 100 && Near(Theme.Zoom, 1f), "back to 100%");
        }

        static void ZoomSaved(string root)
        {
            var s = FizzSettings.CreateDefault();
            Ok(s.UiZoom == 100, "new settings start at 100% zoom");
            s.UiZoom = 130;
            string path = Path.Combine(root, "zoom.json");
            Ok(s.Save(path), "saved");
            Ok(File.ReadAllText(path).Replace(" ", "").Contains("\"uizoom\":130"), "stored as uizoom");
            var back = FizzSettings.Load(path);
            Ok(back.UiZoom == 130, "zoom round-trips");

            back.UiZoom = 999; back.Repair();
            Ok(back.UiZoom == 150, "repair clamps a hand-edited zoom");
            back.UiZoom = 0; back.Repair();
            Ok(back.UiZoom == 100, "missing zoom becomes 100%");
            File.WriteAllText(path, "{\"UiTheme\":\"Dark\"}");
            var old = FizzSettings.Load(path);
            Ok(old.UiZoom == 100 && old.WindowW == 0 && !old.WindowMaximized, "older settings files get 100% and no saved window");
        }

        static void Placement()
        {
            var main = new Rectangle(0, 0, 1920, 1040);
            var def = new Size(WindowPlacement.DefaultW, WindowPlacement.DefaultH);
            var min = new Size(WindowPlacement.MinW, WindowPlacement.MinH);
            Ok(def == new Size(940, 680) && min == new Size(760, 540), "default 940 x 680, minimum 760 x 540");

            var r = WindowPlacement.Restore(Rectangle.Empty, new[] { main }, def, min);
            Ok(r == new Rectangle(490, 180, 940, 680), "nothing saved: default size, centred on the main screen");

            r = WindowPlacement.Restore(new Rectangle(100, 50, 1000, 700), new[] { main }, def, min);
            Ok(r == new Rectangle(100, 50, 1000, 700), "a saved window on screen comes back as it was");

            r = WindowPlacement.Restore(new Rectangle(5000, 3000, 1000, 700), new[] { main }, def, min);
            Ok(r == new Rectangle(460, 170, 1000, 700), "a window on a monitor that's gone is centred on the main screen");

            r = WindowPlacement.Restore(new Rectangle(1500, 900, 1000, 700), new[] { main }, def, min);
            Ok(main.Contains(r) && r.Size == new Size(1000, 700), "half off screen: pulled fully back on");

            r = WindowPlacement.Restore(new Rectangle(300, -600, 1000, 700), new[] { main }, def, min);
            Ok(main.Contains(r), "title bar above the screen: brought back");

            var second = new Rectangle(1920, 0, 2560, 1400);
            r = WindowPlacement.Restore(new Rectangle(2200, 100, 1000, 700), new[] { main, second }, def, min);
            Ok(r == new Rectangle(2200, 100, 1000, 700), "stays on the second monitor when it's there");

            r = WindowPlacement.Restore(new Rectangle(0, 0, 4000, 3000), new[] { main }, def, min);
            Ok(r == main, "never bigger than the work area");

            r = WindowPlacement.Restore(new Rectangle(10, 10, 300, 200), new[] { main }, def, min);
            Ok(r.Width == 760 && r.Height == 540, "never smaller than the minimum");

            var tiny = new Rectangle(0, 0, 640, 480);
            r = WindowPlacement.Restore(Rectangle.Empty, new[] { tiny }, def, min);
            Ok(r == tiny, "a screen smaller than the minimum: fills it");

            Ok(WindowPlacement.Fit(new Rectangle(-50, -50, 800, 600), main, min) == new Rectangle(0, 0, 800, 600), "Fit moves it inside");
            Ok(WindowPlacement.Restore(Rectangle.Empty, null, def, min).Size == def, "no screens reported: still sane");
        }

        static void PlacementSaved(string root)
        {
            var s = FizzSettings.CreateDefault();
            s.WindowX = -1200; s.WindowY = 40; s.WindowW = 1010; s.WindowH = 720; s.WindowMaximized = true;
            string path = Path.Combine(root, "window.json");
            Ok(s.Save(path), "saved");
            var back = FizzSettings.Load(path);
            Ok(back.WindowX == -1200 && back.WindowY == 40 && back.WindowW == 1010 && back.WindowH == 720 && back.WindowMaximized, "window size, place and maximized state round-trip");
            back.WindowW = -5; back.WindowH = 99999; back.Repair();
            Ok(back.WindowW == 0 && back.WindowH == 0, "repair drops a nonsense saved size");
        }

        static void Pages()
        {
            var names = SettingsForm.PageNames;
            Ok(names.SequenceEqual(new[] { "Stats", "Overlay", "Games", "Sensors", "Sessions", "Shortcuts", "Appearance", "Advanced" }), "all pages in order");
            int sc = Array.IndexOf(names, "Shortcuts");
            Ok(sc > 0 && names[sc - 1] == "Sessions" && names[sc + 1] == "Appearance", "Shortcuts sits between Sessions and Appearance");
            Ok(!string.IsNullOrEmpty(Theme.GKeyboard), "Shortcuts has a keyboard icon");
            var d = FizzSettings.CreateDefault();
            Ok(SettingsForm.HotkeyDefaults.SequenceEqual(new[] { d.HotkeyToggle, d.HotkeyLayout, d.HotkeyPreset, d.HotkeyBenchmark }), "Reset all shortcuts goes back to the real defaults");
            Ok(LogoCard.Name_ == "Fizz " + Updater.Current.ToString(3) && LogoCard.Name_ == "Fizz 2.1.1", "About card shows Fizz 2.1.1");
            Ok(LogoCard.Tagline == "A minimal in-game overlay. No hooks, nothing injected.", "About card tagline");
            Ok(ListHost.SnapRows(250, 34) == 238 && ListHost.SnapRows(20, 34) == 34 && ListHost.SnapRows(100, 0) == 100, "lists show whole rows only");
        }

        static void Inset()
        {
            var r = Ui.StrokeRect(10, 20);
            Ok(Near(r.X, 0.5f) && Near(r.Y, 0.5f) && Near(r.Width, 9f) && Near(r.Height, 19f), "1px borders sit on the half pixel, inside the control");
            var i = Ui.Inset(new RectangleF(0, 0, 10, 10), 2);
            Ok(i == new RectangleF(2, 2, 6, 6), "Inset moves every side in");
            var z = Ui.Inset(new RectangleF(0, 0, 3, 3), 4);
            Ok(z.Width == 0 && z.Height == 0, "Inset never goes negative");
            Ok(Ui.StrokeRect(0, 0).Width == 0, "empty control: empty stroke");
        }

        /// <summary>Flat matte: a card is one solid colour edge to edge inside its border (no sheen, no gradient).</summary>
        static void FlatCard()
        {
            var fill = Color.FromArgb(0x11, 0x11, 0x14);
            using (var bmp = new Bitmap(80, 50))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Black);
                Surface.Card(g, Ui.StrokeRect(80, 50), 8, fill, Color.FromArgb(0x23, 0x23, 0x2A));
                bool flat = true;
                for (int y = 6; y < 44; y++)
                    for (int x = 6; x < 74; x++)
                        if (bmp.GetPixel(x, y).ToArgb() != fill.ToArgb()) flat = false;
                Ok(flat, "card inside is one flat colour");
            }
            using (var bmp = new Bitmap(60, 30))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Black);
                var accent = Color.FromArgb(0x4C, 0xC2, 0xFF);
                Surface.Pill(g, Ui.StrokeRect(60, 30), Surface.PrimaryFill(accent, false, false), false);
                var a = bmp.GetPixel(20, 8).ToArgb();
                Ok(a == bmp.GetPixel(40, 22).ToArgb() && a == bmp.GetPixel(30, 15).ToArgb(), "primary button fill is flat top to bottom");
            }
        }

        /// <summary>
        /// Regression guard: no gradient brushes in the app's window, menu and dialog drawing. Overlay.cs is the in-game
        /// overlay itself (its opt-in Frosted backdrop is a glass look on purpose), so it is not part of this check.
        /// </summary>
        static void NoGradients()
        {
            string src = FindSrc();
            if (src == null) { Ok(true, "source folder not found next to the tests (skipped)"); return; }
            // the premium look's gradients live in the shared drawing (Premium.cs, Controls.cs) and the theme previews (Layout.cs); the
            // in-game overlay's opt-in Frosted backdrop stays in Overlay.cs. Nowhere else, so every window looks the same.
            var allowed = new[] { "Overlay.cs", "Premium.cs", "Controls.cs", "Layout.cs" };
            var hits = Directory.GetFiles(src, "*.cs").Where(f => !allowed.Contains(Path.GetFileName(f))).Where(f => { var t = File.ReadAllText(f); return t.Contains("LinearGradientBrush") || t.Contains("PathGradientBrush"); })
                .Select(Path.GetFileName).ToList();
            Ok(hits.Count == 0, "gradient brushes only in the shared premium drawing" + (hits.Count > 0 ? " (" + string.Join(", ", hits) + ")" : ""));
            string settings = File.ReadAllText(Path.Combine(src, "SettingsForm.cs")).Replace("\r\n", "\n"); // Windows checkouts use CRLF
            int a = settings.IndexOf("void BuildAdvancedPage()", StringComparison.Ordinal);
            int b = a < 0 ? -1 : settings.IndexOf("\n        }\n", a, StringComparison.Ordinal);
            Ok(a > 0 && b > a && !settings.Substring(a, b - a).Contains("Hk("), "hotkeys left the Advanced page");
        }

        static string FindSrc()
        {
            foreach (var start in new[] { Directory.GetCurrentDirectory(), AppDomain.CurrentDomain.BaseDirectory })
            {
                var d = new DirectoryInfo(start);
                for (int i = 0; i < 6 && d != null; i++, d = d.Parent)
                {
                    string s = Path.Combine(d.FullName, "src");
                    if (File.Exists(Path.Combine(s, "SettingsForm.cs"))) return s;
                }
            }
            return null;
        }

        static void FontKept()
        {
            var a = Theme.Ui(10f); var b = Theme.Ui(10f); var c = Theme.UiSemi(10f);
            try
            {
                Ok(a.Equals(b) && !ReferenceEquals(a, b), "equal fonts are separate objects (the Font setter keeps the old one)");
                var free = SettingsForm.FontsToFree(new[] { a, c, null, c }, a);
                Ok(!free.Any(x => ReferenceEquals(x, a)), "the font still in use is never freed");
                Ok(free.Length == 1 && ReferenceEquals(free[0], c), "other old fonts are freed once, nulls dropped");
                Ok(SettingsForm.FontsToFree(null, a).Length == 0, "nothing to free is fine");
            }
            finally { a.Dispose(); b.Dispose(); c.Dispose(); }
        }

        static void TrackingMigration(string root)
        {
            Ok(FizzSettings.CreateDefault().SessionTracking, "new settings track sessions");
            string path = Path.Combine(root, "track.json");
            File.WriteAllText(path, "{\"sessiontracking\":false}");
            var s = FizzSettings.Load(path);
            Ok(s.SessionTracking && s.TrackingDefaultApplied, "an older file with tracking off is switched on once");
            s.SessionTracking = false;
            Ok(s.Save(path), "saved with tracking off");
            var back = FizzSettings.Load(path);
            Ok(!back.SessionTracking, "after that, turning it off sticks");
        }

        static void MinimalLook(string root)
        {
            var s = FizzSettings.CreateDefault();
            var m = s.Presets.First(p => p.Name == "Minimal");
            var on = m.Items.Where(i => i.On).Select(i => i.Id).ToArray();
            Ok(on.Length == 7 && on[0] == Stats.Get(Stat.Fps).Key && on.Contains(Stats.Get(Stat.GpuTemp).Key) && on.Contains(Stats.Get(Stat.CpuLoad).Key)
               && on.Contains(Stats.Get(Stat.Vram).Key) && on.Contains(Stats.Get(Stat.Ram).Key), "Minimal shows FPS, GPU, CPU, VRAM and RAM");
            Ok(m.Vertical && m.Background && m.Accent == "#C8C8C8" && Math.Abs(m.FontSize - 15f) < 0.01f && m.Opacity == 96, "Minimal is a stacked card: grey labels, size 15, 96% opacity");

            // an older file whose Minimal is still the FPS-only default gets the new look once
            var old = FizzSettings.CreateDefault();
            int idx = old.Presets.FindIndex(p => p.Name == "Minimal");
            var legacy = new Preset { Name = "Minimal" };
            foreach (var d in Stats.DisplayOrder) legacy.Items.Add(new StatItem { Id = Stats.Get(d).Key, On = d == Stat.Fps, Label = true, Unit = true });
            old.Presets[idx] = legacy;
            old.MinimalDefaultApplied = false;
            Ok(FizzSettings.IsOldMinimal(legacy), "the old FPS-only Minimal is recognised");
            old.Repair();
            Ok(old.Presets[idx].Items.Count(i => i.On) == 7 && old.MinimalDefaultApplied, "and upgraded once");

            // a Minimal the user changed is left alone
            var mine = FizzSettings.CreateDefault();
            var mm = mine.Presets.First(p => p.Name == "Minimal");
            foreach (var i in mm.Items) i.On = i.Id == Stats.Get(Stat.Fps).Key;
            mm.Accent = "#00FF00";
            mine.MinimalDefaultApplied = false; mine.Repair();
            Ok(mine.Presets.First(p => p.Name == "Minimal").Accent == "#00FF00", "a customised Minimal is kept");
        }

        static void MenuOpen()
        {
            Ok(DarkMenuRenderer.OpenProgress(0) == 0f && DarkMenuRenderer.OpenProgress(140) == 1f && DarkMenuRenderer.OpenProgress(9999) == 1f, "menu open animation runs 0 to 1 in 140 ms");
            Ok(DarkMenuRenderer.OpenProgress(70) > 0.5f, "and eases out (more than half way at half time)");
            Ok(DarkMenuRenderer.PillInset >= 4f && DarkMenuRenderer.ArrowInset > DarkMenuRenderer.PillInset, "hover pill and arrows stay inside the menu");
        }

        static void CaptureSetting(string root)
        {
            Ok(FizzSettings.CreateDefault().ShowInCapture, "the overlay shows in screen shares by default");
            string path = Path.Combine(root, "capture.json");
            File.WriteAllText(path, "{\"showincapture\":false}");
            var s = FizzSettings.Load(path);
            Ok(s.ShowInCapture && s.CaptureDefaultApplied, "a 2.0.4 file with it off is switched on once");
            s.ShowInCapture = false;
            Ok(s.Save(path) && File.ReadAllText(path).Replace(" ", "").Contains("\"showincapture\":false"), "stored as showincapture");
            Ok(!FizzSettings.Load(path).ShowInCapture, "after that, turning it off sticks");
        }
    }
}
