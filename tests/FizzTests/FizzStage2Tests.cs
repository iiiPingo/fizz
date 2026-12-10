using System;
using System.Collections.Generic;
using System.Drawing;

namespace Fizz.Tests
{
    /// <summary>Stage 2: motion, themes and accents, drag-to-place, metric order, running-app filter, sensor health. Run: --filter FizzStage2Tests</summary>
    static class FizzStage2Tests
    {
        static void Ok(bool c, string n) { T.Ok(c, "Stage2: " + n); }

        public static void Run()
        {
            Springs();
            Tweens();
            Themes();
            SettingsKeys();
            Placement();
            MetricOrderTests();
            AppFilter();
            Health();
            Logos();
        }

        static void Springs()
        {
            bool wasManual = Motion.ManualClock, wasOn = Motion.Enabled;
            Motion.ManualClock = true;
            Motion.Enabled = true;
            try
            {
                var s = new SpringFloat(null, 0f, 0.18f);
                int changes = 0;
                s.Changed += () => changes++;
                s.SetTarget(100f);
                Ok(Motion.ActiveCount >= 1 && !Motion.TimerRunning, "spring is active, manual clock starts no timer");
                float peak = 0;
                for (int i = 0; i < 240 && s.Active; i++) { Motion.Advance(1 / 120.0); peak = Math.Max(peak, s.Value); }
                Ok(!s.Active && s.Value == 100f, "spring settles exactly on target (" + s.Value + ")");
                Ok(peak <= 100.5f, "critically damped: no visible overshoot (peak " + peak + ")");
                Ok(changes > 3, "raises Changed while moving");
                Ok(Motion.ActiveCount == 0, "0 active animations once settled (timer would stop, 0% idle CPU)");

                // big, uneven frame gaps must not blow up
                var j = new SpringFloat(null, 0f, 0.18f);
                j.SetTarget(50f);
                for (int i = 0; i < 40 && j.Active; i++) Motion.Advance(i % 2 == 0 ? 0.05 : 0.001);
                Ok(!float.IsNaN(j.Value) && Math.Abs(j.Value - 50f) < 1f, "stable with uneven dt");
                while (j.Active) Motion.Advance(0.016);

                // Smooth UI off: everything snaps, no clock
                Motion.Enabled = false;
                var off = new SpringFloat(null, 0f);
                off.SetTarget(10f);
                Ok(off.Value == 10f && !off.Active && Motion.ActiveCount == 0 && !Motion.TimerRunning, "Smooth UI off snaps at once and runs nothing");
                Motion.Enabled = true;
                var a = new SpringFloat(null, 0f); a.SetTarget(5f);
                var b = new SpringFloat(null, 0f); b.SetTarget(7f);
                Motion.Enabled = false; // turning it off mid-animation snaps what's running
                Ok(a.Value == 5f && b.Value == 7f && Motion.ActiveCount == 0, "turning Smooth UI off snaps running animations");
            }
            finally { Motion.Enabled = wasOn; Motion.ManualClock = wasManual; }
        }

        static void Tweens()
        {
            Ok(TweenFloat.QuinticOut(0f) == 0f && TweenFloat.QuinticOut(1f) == 1f, "quintic ends");
            Ok(Math.Abs(TweenFloat.QuinticOut(0.5f) - 0.96875f) < 1e-4, "quintic ease-out midpoint");
            Ok(Math.Abs(TweenFloat.CubicOut(0.5f) - 0.875f) < 1e-4, "cubic ease-out midpoint");
            Ok(TweenFloat.QuinticOut(-1f) == 0f && TweenFloat.QuinticOut(2f) == 1f, "easing clamps");
            bool wasManual = Motion.ManualClock, wasOn = Motion.Enabled;
            Motion.ManualClock = true; Motion.Enabled = true;
            try
            {
                var t = new TweenFloat(null, 168f, 180, TweenFloat.CubicOut);
                t.Start(52f);
                Motion.Advance(0.09);
                Ok(t.Value < 168f && t.Value > 52f, "sidebar width tween is halfway-ish at 90 ms (" + t.Value + ")");
                Motion.Advance(0.1);
                Ok(t.Value == 52f && !t.Active, "sidebar width tween done after 180 ms");
            }
            finally { Motion.Enabled = wasOn; Motion.ManualClock = wasManual; }
        }

        static void Themes()
        {
            Theme.SetMode(ThemeMode.Oled);
            Ok(Theme.Bg.ToArgb() == Color.Black.ToArgb() && Theme.Card == Color.FromArgb(0x11, 0x11, 0x14) && Theme.CardHover == Color.FromArgb(0x19, 0x19, 0x1E)
               && Theme.ControlBg == Color.FromArgb(0x18, 0x18, 0x1D) && Theme.ControlHover == Color.FromArgb(0x23, 0x23, 0x2A)
               && Theme.Border == Color.FromArgb(0x23, 0x23, 0x2A) && Theme.Text == Color.FromArgb(0xF2, 0xF2, 0xF2)
               && Theme.Sub == Color.FromArgb(0x9A, 0x9A, 0xA4) && Theme.Dim == Color.FromArgb(0x68, 0x68, 0x72), "OLED matte tokens");
            Theme.SetMode(ThemeMode.Light);
            Ok(Theme.Hover == Color.FromArgb(0xEF, 0xEA, 0xE0) && !Theme.Hairline.IsEmpty, "Light hover + hairline");
            Theme.SetMode(ThemeMode.Dark);
            Ok(!Theme.Hairline.IsEmpty && Theme.TopRim.IsEmpty, "Dark: a subtle hairline, no rim");

            Ok(Theme.Swatches.Length == 11 && Theme.Swatches[0] == Color.FromArgb(0xFF, 0x5C, 0x9E), "11 family accents, Fizz Pink first");
            var before = Theme.Accent;
            Theme.SetAccent(Color.FromArgb(76, 168, 255));
            Ok(Theme.Accent == Color.FromArgb(76, 168, 255), "app accent switches live");
            Theme.SetAccent(Color.Empty);
            Ok(Theme.Accent == Theme.DefaultAccent, "empty accent falls back to Fizz Pink");
            Theme.SetAccent(before);

            Color c;
            Ok(ColorPickerForm.TryParseHex("#4CA8FF", out c) && c == Color.FromArgb(0x4C, 0xA8, 0xFF), "hex with #");
            Ok(ColorPickerForm.TryParseHex("ff5c9e", out c) && c == Color.FromArgb(0xFF, 0x5C, 0x9E), "hex without #");
            Ok(!ColorPickerForm.TryParseHex("#12345", out c) && !ColorPickerForm.TryParseHex("zzzzzz", out c), "bad hex rejected");
            var rnd = new Random(7);
            int worst = 0;
            for (int i = 0; i < 2000; i++)
            {
                var x = Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256));
                float h, s, v;
                ColorPickerForm.ToHsv(x, out h, out s, out v);
                var y = ColorPickerForm.FromHsv(h, s, v);
                worst = Math.Max(worst, Math.Max(Math.Abs(x.R - y.R), Math.Max(Math.Abs(x.G - y.G), Math.Abs(x.B - y.B))));
            }
            Ok(worst <= 1, "colour picker HSV round trip (worst " + worst + ")");
        }

        static void SettingsKeys()
        {
            var d = FizzSettings.CreateDefault();
            Ok(d.SmoothUi && !d.SidebarCollapsed && d.AppAccent == "#FF5C9E", "2.0 defaults: Smooth UI on, sidebar open, Fizz Pink");
            Ok(d.OffsetX == 0 && d.OffsetY == 0 && !d.Frosted, "no offset, frosted off by default");
            var old = FizzSettings.FromJson("{\"Mode\":\"Auto\",\"Theme\":\"OLED\"}");
            Ok(old.SmoothUi && !old.SidebarCollapsed && old.AppAccent == "#FF5C9E" && !old.Frosted, "1.3.0 files get the 2.0 defaults");
            d.SmoothUi = false; d.SidebarCollapsed = true; d.AppAccent = "#4CA8FF"; d.OffsetX = -12; d.OffsetY = 30; d.Frosted = true;
            string json = d.ToJson();
            Ok(json.Contains("\"smoothui\"") && json.Contains("\"SidebarCollapsed\""), "saved as smoothui / SidebarCollapsed");
            var back = FizzSettings.FromJson(json);
            Ok(!back.SmoothUi && back.SidebarCollapsed && back.AppAccent == "#4CA8FF" && back.OffsetX == -12 && back.OffsetY == 30 && back.Frosted, "2.0 keys round trip");
            Ok(FizzSettings.FromJson("{\"AppAccent\":\"pink\"}").AppAccent == "#FF5C9E", "bad accent repaired");
            Ok(FizzSettings.FromJson("{\"OffsetX\":99999}").OffsetX == 8000, "offset clamped");
        }

        static Native.RECT R(int l, int t, int r, int b) { return new Native.RECT { Left = l, Top = t, Right = r, Bottom = b }; }

        static void Placement()
        {
            var mon = R(0, 0, 1920, 1080);
            var size = new Size(200, 120);
            var legacy = OverlayWindow.PlacedRect("TopRight", 12, mon, size, 1.5f);
            var same = OverlayWindow.PlacedRect("TopRight", 12, 0, 0, mon, size, 1.5f);
            Ok(legacy.Left == same.Left && legacy.Top == same.Top, "no offset = the 1.x placement");
            var moved = OverlayWindow.PlacedRect("TopLeft", 12, 30, 40, mon, size, 1f);
            Ok(moved.Left == 42 && moved.Top == 52, "offset shifts from the corner");
            var clamped = OverlayWindow.PlacedRect("BottomRight", 12, 500, 500, mon, size, 1f);
            Ok(clamped.Right <= 1920 && clamped.Bottom <= 1080 && clamped.Left >= 0, "offset can't push it off screen");

            var c = OverlayPlacement.Clamp(new Point(-50, 2000), size, mon);
            Ok(c.X == 0 && c.Y == 1080 - 120, "clamped onto the screen");
            var snapped = OverlayPlacement.Snap(new Point(20, 25), size, mon, 12, 1f, 14);
            Ok(snapped.X == 12 && snapped.Y == 12, "magnetic snap to the margin edges");
            var free = OverlayPlacement.Snap(new Point(300, 300), size, mon, 12, 1f, 14);
            Ok(free.X == 300 && free.Y == 300, "no snap far from edges");
            var mid = OverlayPlacement.Snap(new Point(855, 300), size, mon, 12, 1f, 14);
            Ok(mid.X == (1920 - 200) / 2, "snaps to the centre line");

            foreach (float sc in new[] { 1f, 1.25f, 1.5f, 2f })
            {
                int bad = 0;
                var rnd = new Random((int)(sc * 100));
                var sz = new Size((int)(160 * sc), (int)(90 * sc));
                for (int i = 0; i < 500; i++)
                {
                    var p = new Point(rnd.Next(-100, 2000), rnd.Next(-100, 1200));
                    string corner; int ox, oy;
                    OverlayPlacement.FromTopLeft(p, sz, mon, 12, sc, out corner, out ox, out oy);
                    var back = OverlayPlacement.Place(corner, 12, ox, oy, mon, sz, sc);
                    var want = OverlayPlacement.Clamp(p, sz, mon);
                    if (Math.Abs(back.Left - want.X) > 1 || Math.Abs(back.Top - want.Y) > 1) bad++;
                }
                Ok(bad == 0, "drag-to-place round trip at " + (int)(sc * 100) + "% (" + bad + " off)");
            }
            string cn; int x0, y0;
            OverlayPlacement.FromTopLeft(new Point(1700, 950), size, mon, 12, 1f, out cn, out x0, out y0);
            Ok(cn == "BottomRight", "nearest corner picked");
            Ok(OverlayPlacement.Hint("TopLeft", 0, 0).Length > 0 && OverlayPlacement.Hint("TopRight", -12, 4).IndexOf('\u2014') < 0, "offset hint (no em dash)");
        }

        static void MetricOrderTests()
        {
            var s = FizzSettings.CreateDefault();
            var items = s.Active.Items;
            int to = MetricOrder.Move(items, 0, 1);
            Ok(to == 1 && items[1].Id == "fps", "move down");
            Ok(MetricOrder.Move(items, 0, -1) == -1, "can't move above the top");
            Ok(MetricOrder.Move(items, items.Count - 1, 1) == -1, "can't move below the bottom");
            string json = s.ToJson();
            var back = FizzSettings.FromJson(json);
            Ok(back.Active.Items[1].Id == "fps" && back.Active.Items[0].Id == items[0].Id, "order saved per preset");
            MetricOrder.ResetOrder(back.Active.Items);
            Ok(back.Active.Items[0].Id == "fps" && back.Active.Items[1].Id == "low1", "reset order = 1.3.0 order");
            bool fpsOn = back.Active.Items[0].On;
            Ok(fpsOn, "reset keeps what's switched on");
            var dup = FizzSettings.FromJson("{\"Presets\":[{\"Name\":\"A\",\"Items\":[{\"Id\":\"gputemp\",\"On\":true},{\"Id\":\"GPUTEMP\",\"On\":false},{\"Id\":\"fps\",\"On\":true}]}]}");
            Ok(dup.Active.Items[0].Id == "gputemp" && dup.Active.Items[0].On && dup.Active.Items[1].Id == "fps", "duplicates dropped, saved order kept");
            Ok(dup.Active.Items.Count == Stats.All.Length, "missing metrics fall back (added, switched off)");
        }

        static void AppFilter()
        {
            var raw = new List<OpenApp>
            {
                new OpenApp { Exe = "eldenring.exe", Title = "ELDEN RING" },
                new OpenApp { Exe = "ELDENRING.EXE", Title = "dupe" },
                new OpenApp { Exe = "explorer.exe", Title = "Downloads" },
                new OpenApp { Exe = "TextInputHost.exe", Title = "x" },
                new OpenApp { Exe = "cs2.exe", Title = "Counter-Strike 2" },
                new OpenApp { Exe = "Discord.exe", Title = "Discord" },
                new OpenApp { Exe = "", Title = "blank" },
                null
            };
            var all = RunningApps.Filter(raw, "", new string[0]);
            Ok(all.Count == 3, "deduped, shell clutter and blanks dropped (" + all.Count + ")");
            Ok(all[0].Title == "Counter-Strike 2" && all[2].Title == "ELDEN RING", "sorted by title");
            Ok(RunningApps.Filter(raw, "elden", new string[0]).Count == 1, "search by title");
            Ok(RunningApps.Filter(raw, "CS2", new string[0]).Count == 1, "search by exe, any case");
            Ok(RunningApps.Filter(raw, "", new[] { "discord.exe" }).Count == 2, "apps already on the list are hidden");
        }

        static void Health()
        {
            Ok(SensorHealth.PawnIo(false, true, false, null) == HealthState.NotInstalled, "PawnIO missing");
            Ok(SensorHealth.PawnIo(true, true, true, null) == HealthState.Ready, "PawnIO ready");
            Ok(SensorHealth.PawnIo(true, false, true, null) == HealthState.Blocked, "PawnIO needs admin");
            Ok(SensorHealth.PawnIo(true, true, false, "FACEIT") == HealthState.Blocked, "PawnIO blocked by anti-cheat");
            Ok(SensorHealth.PresentMon(false, true, false, null) == HealthState.NotInstalled, "PresentMon missing");
            Ok(SensorHealth.PresentMon(true, false, false, null) == HealthState.Blocked, "PresentMon needs admin");
            Ok(SensorHealth.PresentMon(true, true, false, null) == HealthState.Ready, "PresentMon idle but fine");
            Ok(SensorHealth.DetectAntiCheat(new[] { "chrome", "FACEIT.exe" }) == "FACEIT", "FACEIT detected");
            Ok(SensorHealth.DetectAntiCheat(new[] { "vgc" }) == "Riot Vanguard", "Vanguard detected");
            Ok(SensorHealth.DetectAntiCheat(new[] { "notepad.exe" }) == null, "nothing detected");
            string t = SensorHealth.PawnIoText(HealthState.Blocked, true, "FACEIT");
            Ok(t.Contains("FACEIT") && t.IndexOf('\u2014') < 0, "plain note names the anti-cheat (" + t + ")");
        }

        static void Logos()
        {
            using (var bmp = Surface.Logo(48, Color.FromArgb(255, 92, 158)))
                Ok(bmp.Width == 48 && bmp.Height == 48, "logo at the asked size");
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return; // LogoIcon uses user32
            var icon = Surface.LogoIcon(32, Theme.Accent);
            Surface.ClearCache();
            bool fine;
            try { using (var b = icon.ToBitmap()) fine = b.Width == 32; } catch (ObjectDisposedException) { fine = false; }
            icon.Dispose();
            Ok(fine, "window icon survives a logo cache clear");
        }
    }
}
