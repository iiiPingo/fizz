using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace Fizz.Tests
{
    /// <summary>Stage 1: hotkeys, text box shortcuts, crash-safe settings and the watchdog. Run: FizzTests.exe --filter FizzStage1Tests</summary>
    static class FizzStage1Tests
    {
        static void Ok(bool c, string n) { T.Ok(c, "Stage1: " + n); }

        public static void Run()
        {
            HotkeyParsing();
            HotkeyRules();
            LegacyHotkeys();
            WordDeletion();
            UndoHistory();
            SettingsFiles();
            Watchdog();
            Guards();
        }

        static void HotkeyParsing()
        {
            Keys k;
            Ok(HotkeySpec.TryParse("Ctrl+Alt+F", out k) && k == (Keys.Control | Keys.Alt | Keys.F), "1.3.0 default Ctrl+Alt+F");
            Ok(HotkeySpec.TryParse("Ctrl+Alt+L", out k) && k == (Keys.Control | Keys.Alt | Keys.L), "1.3.0 default Ctrl+Alt+L");
            Ok(HotkeySpec.TryParse("Ctrl+Alt+P", out k) && k == (Keys.Control | Keys.Alt | Keys.P), "1.3.0 default Ctrl+Alt+P");
            Ok(HotkeySpec.TryParse("ctrl + shift + f10", out k) && k == (Keys.Control | Keys.Shift | Keys.F10), "spaces and case");
            Ok(HotkeySpec.TryParse("Alt+1", out k) && k == (Keys.Alt | Keys.D1), "digits");
            Ok(HotkeySpec.TryParse("Control+X", out k) && k == (Keys.Control | Keys.X), "Control spelled out");
            Ok(HotkeySpec.TryParse("None", out k) && k == Keys.None, "None = Unassigned");
            Ok(HotkeySpec.TryParse("Unassigned", out k) && k == Keys.None, "Unassigned reads back");
            Ok(HotkeySpec.TryParse("", out k) && k == Keys.None && HotkeySpec.TryParse(null, out k) && k == Keys.None, "blank = Unassigned");
            Ok(!HotkeySpec.TryParse("Ctrl+Alt+Banana", out k), "junk rejected");
            Ok(HotkeySpec.TryParse("F7", out k) && k == Keys.F7, "single F key");

            foreach (var combo in new[] { Keys.Control | Keys.Alt | Keys.F, Keys.Shift | Keys.F5, Keys.F24, Keys.Control | Keys.Oemcomma,
                                          Keys.Alt | Keys.NumPad3, Keys.Control | Keys.Shift | Keys.D9, Keys.Control | Keys.Alt | Keys.Home })
            {
                Keys back;
                string text = HotkeySpec.Format(combo);
                Ok(HotkeySpec.TryParse(text, out back) && back == combo, "round trip " + text);
            }
            Ok(HotkeySpec.Format(Keys.Control | Keys.Alt | Keys.F) == "Ctrl+Alt+F", "format order Ctrl, Alt, key");
            Ok(HotkeySpec.Format(Keys.Control | Keys.Alt | Keys.Shift | Keys.D2) == "Ctrl+Alt+Shift+2", "format digits plain");
            Ok(HotkeySpec.Format(Keys.None) == "None" && HotkeySpec.Display(Keys.None) == "Unassigned", "None saved, Unassigned shown");
            Ok(HotkeySpec.IsUnassigned("none") && HotkeySpec.IsUnassigned(" ") && !HotkeySpec.IsUnassigned("F5"), "IsUnassigned");
        }

        static void HotkeyRules()
        {
            Ok(!HotkeySpec.IsValid(Keys.A), "bare letter rejected");
            Ok(!HotkeySpec.IsValid(Keys.Space), "bare Space rejected");
            Ok(!HotkeySpec.IsValid(Keys.D5), "bare digit rejected");
            Ok(!HotkeySpec.IsValid(Keys.Shift | Keys.A), "Shift+letter rejected (it just types a capital)");
            Ok(!HotkeySpec.IsValid(Keys.Control | Keys.ControlKey), "modifier-only rejected");
            Ok(!HotkeySpec.IsValid(Keys.ShiftKey) && !HotkeySpec.IsValid(Keys.Menu), "Shift / Alt alone rejected");
            Ok(HotkeySpec.IsValid(Keys.F1) && HotkeySpec.IsValid(Keys.F24), "F1 to F24 alone allowed");
            Ok(HotkeySpec.IsValid(Keys.Control | Keys.A) && HotkeySpec.IsValid(Keys.Alt | Keys.Space), "Ctrl / Alt + key allowed");
            Ok(HotkeySpec.IsValid(Keys.Shift | Keys.F5), "Shift + F key allowed");
            Ok(HotkeySpec.IsValid(Keys.None), "Unassigned is valid");

            uint mods, vk;
            Ok(HotkeySpec.ToNative(Keys.Control | Keys.Alt | Keys.F, out mods, out vk) && mods == (Native.MOD_CONTROL | Native.MOD_ALT) && vk == 0x46, "to RegisterHotKey args");
            Ok(HotkeySpec.ToNative(Keys.F9, out mods, out vk) && mods == 0 && vk == 0x78, "F9 needs no modifier");
            Ok(!HotkeySpec.ToNative(Keys.None, out mods, out vk), "Unassigned registers nothing");

            var all = new List<Keys> { Keys.Control | Keys.Alt | Keys.F, Keys.Control | Keys.Alt | Keys.L, Keys.Control | Keys.Alt | Keys.F };
            Ok(HotkeySpec.FindConflict(all, 2) == 0 && HotkeySpec.FindConflict(all, 0) == 2, "conflict found and named");
            Ok(HotkeySpec.FindConflict(all, 1) == -1, "no false conflict");
            var none = new List<Keys> { Keys.None, Keys.None, Keys.F5 };
            Ok(HotkeySpec.FindConflict(none, 0) == -1, "two Unassigned slots never clash");
        }

        static void LegacyHotkeys()
        {
            uint m, v;
            Ok(HubWindow.ParseHotkey("Ctrl+Alt+F", out m, out v) && m == (Native.MOD_CONTROL | Native.MOD_ALT) && v == 0x46, "hub reads 1.3.0 hotkeys");
            Ok(HubWindow.ParseHotkey("F8", out m, out v) && m == 0 && v == 0x77, "hub reads a single F key");
            Ok(!HubWindow.ParseHotkey("None", out m, out v), "hub: None is not a key");
            Ok(!HubWindow.ParseHotkey("F", out m, out v), "hub: bare letter still needs a modifier");
            Ok(HubWindow.ParseHotkey("Win+Alt+F", out m, out v) && (m & Native.MOD_WIN) != 0, "hub still reads hand-written Win combos");

            var s = FizzSettings.FromJson("{\"HotkeyToggle\":\"None\",\"HotkeyLayout\":\"\",\"HotkeyPreset\":\"F6\"}");
            Ok(s.HotkeyToggle == "None", "Unassigned survives repair");
            Ok(s.HotkeyLayout == "Ctrl+Alt+L", "blank gets the 1.3.0 default");
            Ok(s.HotkeyPreset == "F6", "F key kept");
            var d = FizzSettings.CreateDefault();
            Ok(d.HotkeyToggle == "Ctrl+Alt+F" && d.HotkeyLayout == "Ctrl+Alt+L" && d.HotkeyPreset == "Ctrl+Alt+P", "defaults unchanged");
        }

        static void WordDeletion()
        {
            int c;
            Ok(TextInputs.DeletePrevWord("hello world", 11, out c) == "hello " && c == 6, "Ctrl+Backspace deletes the last word");
            Ok(TextInputs.DeletePrevWord("hello world  ", 13, out c) == "hello " && c == 6, "Ctrl+Backspace skips trailing spaces");
            Ok(TextInputs.DeletePrevWord("C:\\Games\\cs2.exe", 16, out c) == "C:\\Games\\cs2." && c == 13, "stops at punctuation");
            Ok(TextInputs.DeletePrevWord("one", 0, out c) == "one" && c == 0, "nothing before the caret");
            Ok(TextInputs.DeletePrevWord("abc def", 5, out c) == "abc ef" && c == 4, "from the middle of a word");
            Ok(TextInputs.DeleteNextWord("hello world", 0, out c) == " world" && c == 0, "Ctrl+Delete deletes the next word");
            Ok(TextInputs.DeleteNextWord("hello world", 5, out c) == "hello" && c == 5, "Ctrl+Delete on a space takes the space and the word");
            Ok(TextInputs.DeleteNextWord("end", 3, out c) == "end", "nothing after the caret");
            string r = TextInputs.DeletePrevWord("hello world", 11, out c);
            Ok(r.IndexOf('\u007F') < 0, "no 0x7F box character");
            Ok(TextInputs.PrevWordStart("a b", 3) == 2 && TextInputs.NextWordEnd("a b", 0) == 1, "word edges");
        }

        static void UndoHistory()
        {
            var h = new TextUndoHistory("");
            h.Record("abc", 3, true);
            h.Record("abc def", 7, true);
            h.Record("abc def ghi", 11, true);
            string t; int c;
            Ok(h.CanUndo && h.Undo(out t, out c) && t == "abc def" && c == 7, "undo 1 step");
            Ok(h.Undo(out t, out c) && t == "abc", "undo 2 steps (multi-step)");
            Ok(h.Redo(out t, out c) && t == "abc def", "redo");
            h.Record("abc def!", 8, true);
            Ok(!h.CanRedo, "typing after undo clears redo");
            Ok(h.Undo(out t, out c) && t == "abc def", "undo after a new edit");
            var cap = new TextUndoHistory("", 5);
            for (int i = 0; i < 50; i++) cap.Record("x" + i, 2, true);
            int steps = 0;
            while (cap.Undo(out t, out c)) steps++;
            Ok(steps <= 5, "history is capped (" + steps + " steps)");
        }

        static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "fizz-stage1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static void SettingsFiles()
        {
            string dir = TempDir();
            try
            {
                string path = Path.Combine(dir, "settings.json");
                var s = FizzSettings.CreateDefault();
                s.HotkeyToggle = "F9";
                Ok(s.Save(path), "save works");
                Ok(File.Exists(path) && !File.Exists(path + ".tmp"), "no .tmp left behind");
                var bytes = File.ReadAllBytes(path);
                Ok(bytes.Length > 3 && !(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF), "no UTF-8 BOM");
                var back = FizzSettings.Load(path);
                Ok(back.HotkeyToggle == "F9" && !back.SaveBlocked, "load round trip");
                back.HotkeyToggle = "F10";
                Ok(back.Save(path) && FizzSettings.Load(path).HotkeyToggle == "F10", "second save replaces the first");

                // garbled file: defaults, a backup copy, and saving is allowed (the old text is kept in the copy)
                File.WriteAllText(path, "{ this is not json");
                var broken = FizzSettings.Load(path);
                Ok(broken.Presets.Count == 3 && !broken.SaveBlocked, "garbled settings fall back to defaults");
                Ok(Directory.GetFiles(dir, "settings.broken-*.json").Length == 1, "garbled file is backed up first");

                // locked file (another program has it open exclusively): never overwrite it with defaults
                s.Save(path);
                string before = File.ReadAllText(path);
                using (var hold = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    bool lockWorks;
                    try { File.ReadAllText(path); lockWorks = false; } catch (IOException) { lockWorks = true; }
                    if (lockWorks)
                    {
                        var locked = FizzSettings.Load(path);
                        Ok(locked.SaveBlocked, "locked file: runs on defaults but marks saving as blocked");
                        Ok(!locked.Save(path), "locked file: save refuses");
                        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                        {
                            // Windows refuses to replace a file another program holds open; Linux renames over it regardless
                            var other = FizzSettings.CreateDefault();
                            Ok(!other.Save(path), "save into a locked file gives up cleanly");
                            Ok(!File.Exists(path + ".tmp"), "failed save leaves no .tmp");
                        }
                    }
                    else Console.WriteLine("  (this runtime doesn't enforce file locks; locked-file checks run on Windows)");
                }
                Ok(File.ReadAllText(path) == before, "locked file content untouched");
                Ok(FizzSettings.Load(Path.Combine(dir, "missing.json")).Presets.Count == 3, "missing file = defaults");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        static void Watchdog()
        {
            Ok(WatchdogPolicy.DelayMs(1) == 1000 && WatchdogPolicy.DelayMs(2) == 2000 && WatchdogPolicy.DelayMs(3) == 4000 && WatchdogPolicy.DelayMs(5) == 16000,
                "backoff doubles: 1, 2, 4 ... 16 s");
            Ok(WatchdogPolicy.DelayMs(7) == 60000 && WatchdogPolicy.DelayMs(40) == 60000, "backoff capped at 60 s");
            var list = new List<DateTime>();
            var t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            Ok(WatchdogPolicy.RecordCrash(list, t0) == 1, "first crash");
            Ok(WatchdogPolicy.RecordCrash(list, t0.AddMinutes(3)) == 2, "second crash");
            Ok(WatchdogPolicy.RecordCrash(list, t0.AddMinutes(12)) == 2, "crashes older than 10 min are forgotten (rolling window)");
            Ok(list[0] == t0.AddMinutes(3), "the 12-min-old crash was the one dropped");
            Ok(!WatchdogPolicy.ShouldGiveUp(4) && WatchdogPolicy.ShouldGiveUp(5), "gives up at 5 crashes in the window");
            var burst = new List<DateTime>();
            int n = 0;
            for (int i = 0; i < 5; i++) n = WatchdogPolicy.RecordCrash(burst, t0.AddSeconds(i * 30));
            Ok(WatchdogPolicy.ShouldGiveUp(n), "a crash loop stops restarting");
        }

        static void Guards()
        {
            long f = 1000000; // ticks per second
            Ok(!SampleGuard.IsStale(0, 50 * f, f, 500), "no sample yet is not stale");
            Ok(!SampleGuard.IsStale(10 * f, 14 * f, f, 500), "4 s old at 2x per second is fine");
            Ok(SampleGuard.IsStale(10 * f, 16 * f, f, 500), "6 s old is stale (hung sensor read)");
            Ok(!SampleGuard.IsStale(10 * f, 15 * f, f, 1000), "1x per second allows 6 s");
            Ok(SampleGuard.IsStale(10 * f, 17 * f, f, 1000), "1x per second: 7 s is stale");

            string scrubbed = Log.Scrub(@"Could not find C:\Users\Anna\AppData\Roaming\Fizz\x.json", @"C:\Users\Anna", "Anna");
            Ok(scrubbed.Contains("%USERPROFILE%") && !scrubbed.Contains("Anna"), "crash.log text loses the user folder (" + scrubbed + ")");
            Ok(Log.Scrub(@"D:\Users\anna\x", @"C:\Users\Anna", "Anna") == @"D:\Users\<user>\x", "user name in other drives' paths too");
        }
    }
}
