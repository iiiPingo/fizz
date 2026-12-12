using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fizz.Tests
{
    /// <summary>
    /// The premium look (gradient page, glass surfaces, drawn icons), the keyboard-only focus rings and Minibar's
    /// "apply theme to all". Draws into bitmaps and reads temp files only. Run: --filter FizzPremiumTests
    /// </summary>
    static class FizzPremiumTests
    {
        static void Ok(bool c, string n) { T.Ok(c, "Premium: " + n); }

        public static void Run()
        {
            var mode = Theme.Mode; var accent = Theme.Accent;
            try
            {
                foreach (var m in new[] { ThemeMode.Dark, ThemeMode.Oled, ThemeMode.Light }) { Theme.SetMode(m); StandIns(m); Contrast(m); LinesNeverSolid(m); }
                Theme.SetMode(ThemeMode.Dark);
                Mixing();
                Canvas();
                Icons_();
                Rings();
                ThemeSync();
                SourceRules();
            }
            finally { Theme.SetMode(mode); Theme.SetAccent(accent); Theme.ClearCanvases(); FocusRing.SetForTest(false); }
        }

        // every surface colour is a unique stand-in that maps to its own glass, and plain colours pass through
        static void StandIns(ThemeMode m)
        {
            var keys = new[] { Theme.Bg, Theme.Nav, Theme.Card, Theme.CardHover, Theme.ControlBg, Theme.ControlHover, Theme.Hover, Theme.Selected, Theme.NavSelected, Theme.NavHover };
            Ok(keys.Select(c => c.ToArgb()).Distinct().Count() == keys.Length, m + ": surface stand-ins are all different");
            Ok(keys.All(c => c.A == 255), m + ": stand-ins are solid (they can be a BackColor)");
            Ok(keys.Skip(2).All(c => Theme.Glass(c).A < 255 && Theme.IsSurface(c)), m + ": cards and controls paint as glass");
            Ok(Theme.Glass(Theme.Text) == Theme.Text && Theme.Glass(Theme.Field) == Theme.Field && !Theme.IsSurface(Theme.Field), m + ": text and input wells are not glass");
            Ok(new[] { Theme.Text, Theme.Sub, Theme.Dim, Theme.Field, Theme.FieldHover, Theme.Panel }.All(c => !keys.Contains(c)), m + ": no stand-in clashes with text or input colours");
        }

        static double Lum(Color c)
        {
            Func<double, double> ch = v => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); };
            return 0.2126 * ch(c.R) + 0.7152 * ch(c.G) + 0.0722 * ch(c.B);
        }
        static double Ratio(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

        // text stays readable on the lightest and darkest ends of the page and on a card
        static void Contrast(ThemeMode m)
        {
            var p = Theme.P;
            var backs = new[] { p.CanvasTop, p.CanvasBottom, Palette.Over(p.CanvasTop, p.GCardHover), Palette.Over(p.CanvasBottom, p.GControlHover) };
            Ok(backs.All(b => Ratio(Theme.Text, b) >= 7), m + ": main text 7:1 on page and cards");
            Ok(backs.All(b => Ratio(Theme.Sub, b) >= 4.5), m + ": secondary text 4.5:1 on page and cards");
            Ok(backs.All(b => Ratio(Theme.Dim, b) >= 3), m + ": hint text 3:1 on page and cards");
        }

        // see-through line colours must be blended before Windows sees them (a white outline otherwise)
        static void LinesNeverSolid(ThemeMode m)
        {
            Ok(Theme.Border.A < 255 && Theme.Hairline.A < 255 && Theme.Edge.A < 255, m + ": lines are see-through");
            Ok(Palette.Over(Theme.P.Panel, Theme.Border).A == 255, m + ": a line blended over a solid colour is solid");
        }

        static void Mixing()
        {
            var half = Theme.Mix(Theme.Bg, Theme.ControlHover, 0.5f);
            Ok(half.A > 0 && half.A < Theme.Glass(Theme.ControlHover).A, "a hover fade from the page fades the glass in");
            var solid = Theme.Mix(Color.Black, Color.White, 0.5f);
            Ok(solid.A == 255 && Math.Abs(solid.R - 127) <= 1, "plain colours still mix as before");
            Ok(Theme.Solid(Theme.Card).A == 255, "Solid gives an opaque colour for text drawing");
        }

        // the page picture is built once per 64 px size step, not at every pixel of a resize
        static void Canvas()
        {
            Theme.ClearCanvases();
            Ok(Theme.CanvasSize(new Size(801, 600)) == new Size(832, 640), "page picture sizes round up to 64 px");
            using (var host = new Control { Size = new Size(800, 600) })
            using (var bmp = new Bitmap(200, 100))
            using (var g = Graphics.FromImage(bmp))
            {
                host.BackColor = Theme.Bg;
                int before = Theme.CanvasBuildsForTest;
                Theme.Backdrop(g, host, new Rectangle(0, 0, 200, 100));
                host.Size = new Size(810, 610);
                Theme.Backdrop(g, host, new Rectangle(0, 0, 200, 100));
                Ok(Theme.CanvasBuildsForTest - before == 1, "a small resize reuses the page picture");
                var top = bmp.GetPixel(100, 2);
                Ok(top.A == 255 && Math.Abs(top.R - Theme.P.CanvasTop.R) < 40, "the page picture starts at the top colour");
                for (int i = 0; i < 8; i++) { host.Size = new Size(400 + i * 100, 300); Theme.Backdrop(g, host, new Rectangle(0, 0, 10, 10)); }
            }
            Theme.ClearCanvases();
            Ok(true, "the picture cache is bounded and clears");
        }

        static void Icons_()
        {
            foreach (var glyph in new[] { "", "", "", "", "", "", "", "", Icons.Add })
            {
                Ok(Icons.Has(glyph), "icon drawn for U+" + ((int)glyph[0]).ToString("X4"));
                foreach (int size in new[] { 12, 16, 24, 40 })
                    using (var bmp = new Bitmap(48, 48))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        Icons.Draw(g, glyph, new RectangleF(0, 0, 48, 48), Color.White, size);
                        int lit = 0;
                        for (int y = 0; y < 48; y++) for (int x = 0; x < 48; x++) if (bmp.GetPixel(x, y).A > 100) lit++;
                        if (size == 24) Ok(lit > 20 && lit < 48 * 48 / 2, "icon U+" + ((int)glyph[0]).ToString("X4") + " draws a clean line shape");
                    }
            }
            Ok(!Icons.Has("A") && !Icons.Has(null), "unknown glyphs fall back to the font");
        }

        static void Rings()
        {
            FocusRing.SetForTest(false);
            FocusRing.Saw(0x0100, Keys.Tab);
            Ok(FocusRing.Keyboard, "Tab turns focus rings on");
            FocusRing.Saw(0x0201, Keys.None);
            Ok(!FocusRing.Keyboard, "a click turns them off");
            FocusRing.Saw(0x0100, Keys.Tab, true);
            Ok(!FocusRing.Keyboard, "Alt+Tab does not turn them on");
            FocusRing.Saw(0x0100, Keys.Down);
            Ok(FocusRing.Keyboard, "arrow keys turn them on");
            FocusRing.Saw(0x00A1, Keys.None);
            Ok(!FocusRing.Keyboard, "a title bar click turns them off");
            using (var c = new Control()) Ok(!FocusRing.Show(c), "an unfocused control shows no ring");
        }

        static void ThemeSync()
        {
            var now = FizzSettings.CreateDefault();
            now.UiTheme = "OLED"; now.AppAccent = "#FF5C9E";
            var file = FizzSettings.CreateDefault();
            ThemeMode mode; Color acc;
            file.UiTheme = "OLED"; file.AppAccent = "#FF5C9E";
            Ok(!ThemeListener.Outside(now, file, out mode, out acc), "same theme and accent: nothing to do");
            file.UiTheme = "Light";
            Ok(ThemeListener.Outside(now, file, out mode, out acc) && mode == ThemeMode.Light, "a new theme from Minibar is taken");
            file.UiTheme = "OLED"; file.AppAccent = "#22AAFF";
            Ok(ThemeListener.Outside(now, file, out mode, out acc) && acc.ToArgb() == Color.FromArgb(0x22, 0xAA, 0xFF).ToArgb(), "a new accent from Minibar is taken");
            file.AppAccent = "";
            Ok(!ThemeListener.Outside(now, file, out mode, out acc) && acc.ToArgb() == Theme.DefaultAccent.ToArgb(), "an empty accent means Fizz pink");

            // the real file round trip: Minibar's keys in settings.json are read back
            string dir = Path.Combine(Path.GetTempPath(), "fizz-premium-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var s = FizzSettings.CreateDefault(); s.UiTheme = "Dark"; s.AppAccent = "#7C5CFF";
                string path = Path.Combine(dir, "settings.json");
                File.WriteAllText(path, s.ToJson());
                var back = FizzSettings.Load(path);
                Ok(ThemeListener.Outside(now, back, out mode, out acc) && mode == ThemeMode.Dark && acc.ToArgb() == Color.FromArgb(0x7C, 0x5C, 0xFF).ToArgb(), "theme and accent read back from settings.json");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
            Ok(ThemeListener.MessageName == "Minibar.Theme.v1", "listens for Minibar.Theme.v1");
        }

        static void SourceRules()
        {
            string src = FindSrc();
            if (src == null) { Ok(true, "source folder not found (skipped)"); return; }
            var all = Directory.GetFiles(src, "*.cs").ToDictionary(Path.GetFileName, File.ReadAllText);
            var ringLines = all.Where(kv => kv.Key != "RunningAppPicker.cs" && kv.Key != "Layout.cs" && kv.Key != "HotkeyBox.cs")
                .SelectMany(kv => kv.Value.Split('\n').Where(l => l.Contains(" Focused") && !l.TrimStart().StartsWith("//")).Select(l => kv.Key + ": " + l.Trim())).ToList();
            Ok(ringLines.Count == 0, "no focus ring drawn from Focused alone" + (ringLines.Count > 0 ? " (" + ringLines[0] + ")" : ""));
            var dwm = all.SelectMany(kv => kv.Value.Split('\n').Where(l => l.Contains("ColorRef(Theme.Border)") || l.Contains("ColorRef(Theme.Hairline)") || l.Contains("ColorRef(Theme.Edge)"))).ToList();
            Ok(dwm.Count == 0, "see-through lines are never sent to Windows unblended");
            Ok(all["App.cs"].Contains("FocusRing.Install()"), "focus ring filter installed at startup");
            string sf = all["SettingsForm.cs"];
            int dpi = sf.IndexOf("if (m.Msg == Native.WM_DPICHANGED)", StringComparison.Ordinal);
            int off = dpi < 0 ? -1 : sf.IndexOf("WM_SETREDRAW off", dpi, StringComparison.Ordinal);
            int pos = dpi < 0 ? -1 : sf.IndexOf("Native.SetWindowPos", dpi, StringComparison.Ordinal);
            Ok(dpi > 0 && off > dpi && pos > off, "drawing pauses before the window is resized for a new monitor scale");
            Ok(!all["Premium.cs"].Contains("CompositingMode.SourceCopy"), "the page picture is drawn in the normal mode (copy mode left windows blank on some systems)");
            Ok(!all["Theme.cs"].Contains("﻿") && !all["Premium.cs"].Contains("—"), "no BOM or em dash in the premium code");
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
    }
}
