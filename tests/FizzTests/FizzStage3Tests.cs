using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Fizz.Tests
{
    /// <summary>
    /// Stage 3: lows and smoothness math, temp warnings, ignore list and per-game layout, session store and recorder,
    /// diagnostic export, updater parsing and install with rollback. Temp folders only, no network. Run: --filter FizzStage3Tests
    /// </summary>
    static class FizzStage3Tests
    {
        static void Ok(bool c, string n) { T.Ok(c, "Stage3: " + n); }
        static bool Near(float a, float b, float tol) { return !float.IsNaN(a) && Math.Abs(a - b) <= tol; }

        public static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "fizz-stage3-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Lows();
                LiveLows();
                Graph();
                TempWarnings();
                NewMetric();
                IgnoreAndLayout();
                NewSettingsOff();
                Store(Path.Combine(root, "store"));
                Recorder(Path.Combine(root, "rec"));
                Benchmarks(Path.Combine(root, "bench"));
                Export(Path.Combine(root, "export"));
                Versions();
                Release();
                Install(Path.Combine(root, "install"));
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }

        // ---------- 3A ----------

        static void Lows()
        {
            // 1000 frames: 990 at 10 ms (100 fps), 9 at 20 ms, 1 at 50 ms
            var ms = new float[1000];
            for (int i = 0; i < ms.Length; i++) ms[i] = 10f;
            for (int i = 0; i < 9; i++) ms[i * 100 + 5] = 20f;
            ms[777] = 50f;
            var scratch = new float[1000];
            float low1 = FrameMath.LowFps(ms, 1000, 0.01, scratch);
            float low01 = FrameMath.LowFps(ms, 1000, 0.001, scratch);
            Ok(Near(low1, 1000f * 10 / (9 * 20 + 50), 0.05f), "1% low = average of the slowest 10 frames (" + low1 + ")");
            Ok(Near(low01, 20f, 0.01f), "0.1% low = the single worst frame here (" + low01 + ")");
            Ok(FrameMath.LowFps(ms, 0, 0.01, scratch).Equals(float.NaN) || float.IsNaN(FrameMath.LowFps(ms, 0, 0.01, scratch)), "no frames: NaN");
            Ok(Near(FrameMath.Median(ms, 1000, scratch), 10f, 0.001f), "median frametime");
            float smooth; int stutters;
            FrameMath.Smoothness(ms, 1000, scratch, out smooth, out stutters);
            Ok(stutters == 1 && Near(smooth, 99.9f, 0.01f), "stutter = over 2x the median (" + stutters + ", " + smooth + "%)");

            var h = new Histogram();
            foreach (var v in ms) h.Add(v);
            Ok(h.Count == 1000 && Near(h.AvgFps, 1000f * 1000 / ms.Sum(), 0.1f), "histogram average FPS");
            Ok(Near(h.LowFps(0.001), 20f, 0.1f) && Near(h.LowFps(0.01), low1, 0.3f), "histogram lows match the exact math");
            Ok(h.CountAbove(2f * h.Median()) == 1, "histogram stutter count");
            h.Add(float.NaN); h.Add(-1);
            Ok(h.Count == 1000, "junk frametimes ignored");
        }

        static void LiveLows()
        {
            var fs = new FrameStats();
            fs.SetTarget(42);
            long now = 1000 * fs.Freq;
            var seen = new List<float>();
            fs.TargetFrame = ms => seen.Add(ms);
            // 3 s of 200 frames/s at 5 ms, one 40 ms hitch
            for (int i = 0; i < 600; i++)
            {
                float f = i == 300 ? 40f : 5f;
                fs.Add(new PmRow { Pid = 42, Swap = 7, FrameMs = f, Mode = PresentModes.IndependentFlip }, now - fs.Freq * 3 + fs.Freq * i / 200);
            }
            fs.Add(new PmRow { Pid = 99, Swap = 1, FrameMs = 100f }, now); // another process: ignored
            var r = fs.Compute(now);
            Ok(Near(r.Fps, 200f, 1f), "live FPS (" + r.Fps + ")");
            Ok(Near(r.Low01, 25f, 0.5f), "live 0.1% low catches the hitch (" + r.Low01 + ")");
            Ok(r.Low01 <= r.Low1 && r.Low1 <= r.Fps, "0.1% low <= 1% low <= FPS");
            Ok(seen.Count == 600, "every target frame reaches session tracking (" + seen.Count + ")");
            var buf = new float[OverlayContent.GraphCap];
            int n = fs.CopyRecent(buf);
            Ok(n == FrameStats.GraphFrames && buf[n - 1] == 5f, "graph ring keeps the last " + FrameStats.GraphFrames + " frames, newest last");
            fs.SetTarget(43);
            Ok(fs.CopyRecent(buf) == 0, "switching games clears the graph");
        }

        static void Graph()
        {
            var flat = new float[100];
            for (int i = 0; i < flat.Length; i++) flat[i] = 6.9f;
            Ok(Near(OverlayContent.GraphTop(flat, 100), 33.3f, 0.01f), "steady game: graph scale stays at 33.3 ms");
            flat[50] = 60f;
            Ok(Near(OverlayContent.GraphTop(flat, 100), 69f, 0.01f), "a spike gets headroom");
            flat[50] = 500f;
            Ok(OverlayContent.GraphTop(flat, 100) == 100f, "scale capped at 100 ms");
            var a = new OverlayContent(); var b = new OverlayContent();
            a.GraphCount = 2; a.GraphStamp = 1; b.CopyFrom(a);
            Ok(a.SameAs(b), "graph content copies");
            a.GraphStamp++;
            Ok(!a.SameAs(b), "a new graph frame forces a redraw");
        }

        static void TempWarnings()
        {
            Tone t;
            Ok(Stats.TempWarning(Stat.CpuTemp, 84.9f, out t) && t == Tone.Good, "CPU 84.9: fine");
            Ok(Stats.TempWarning(Stat.CpuTemp, 85f, out t) && t == Tone.Warn, "CPU 85: amber");
            Ok(Stats.TempWarning(Stat.CpuTemp, 95f, out t) && t == Tone.Bad, "CPU 95: red");
            Ok(Stats.TempWarning(Stat.GpuTemp, 79f, out t) && t == Tone.Good, "GPU 79: fine");
            Ok(Stats.TempWarning(Stat.GpuTemp, 80f, out t) && t == Tone.Warn, "GPU 80: amber");
            Ok(Stats.TempWarning(Stat.GpuTemp, 90f, out t) && t == Tone.Bad, "GPU 90: red");
            Ok(!Stats.TempWarning(Stat.GpuLoad, 99f, out t) && !Stats.TempWarning(Stat.CpuTemp, float.NaN, out t), "only temps, only real readings");
            var snap = new Snapshot { GpuTemp = 82 };
            var off = new ThresholdSetting { Enabled = false, Amber = 75, Red = 85 };
            Ok(Stats.ToneFor(Stat.GpuTemp, snap, off, false) == Tone.Normal, "warnings off: your own colour settings rule");
            Ok(Stats.ToneFor(Stat.GpuTemp, snap, off, true) == Tone.Warn, "warnings on: 82°C GPU is amber");
        }

        static void NewMetric()
        {
            Ok(Stats.Get(Stat.Low01).Key == "low01" && (int)Stat.Low01 == 19, "0.1% low appended (1.3.0 indexes unchanged)");
            Ok(Stats.DisplayRank(Stat.Low01) == Stats.DisplayRank(Stat.Low1) + 1, "listed right under 1% low");
            var s = new Snapshot { Low01 = 61.6f };
            Ok(Stats.Format(Stat.Low01, s, true) == "62 fps" && Stats.Format(Stat.Low01, new Snapshot(), true) == "--", "formats like the other lows");
            // a 1.3.0 settings file gains low01 right after low1, switched off
            var old = FizzSettings.FromJson("{\"Presets\":[{\"Name\":\"A\",\"Items\":[{\"Id\":\"gputemp\",\"On\":true},{\"Id\":\"low1\",\"On\":true},{\"Id\":\"fps\",\"On\":true}]}]}");
            var items = old.Active.Items;
            int i1 = items.FindIndex(x => x.Id == "low1"), i01 = items.FindIndex(x => x.Id == "low01");
            Ok(i01 == i1 + 1 && !items[i01].On && items[0].Id == "gputemp", "old preset: low01 lands under low1, off, rest of the order kept");
            Ok(old.Threshold(Stat.Low01) != null, "low01 gets colour thresholds");
            var fresh = FizzSettings.CreateDefault();
            Ok(!fresh.Active.Items.First(x => x.Id == "low01").On, "new installs: 0.1% low starts off");
        }

        static void IgnoreAndLayout()
        {
            var s = FizzSettings.CreateDefault();
            Ok(s.IgnoreApps.Count == 0 && !s.IsIgnored("obs64.exe"), "ignore list starts empty");
            s.IgnoreApps.Add("OBS64.exe");
            Ok(s.IsIgnored("obs64.exe") && !s.IsIgnored("obs.exe") && !s.IsIgnored(null), "ignore match is exact, any case");
            var back = FizzSettings.FromJson(s.ToJson());
            Ok(back.IsIgnored("obs64.exe"), "ignore list saved");

            Ok(GameLayouts.Normalize("compact") == "Compact" && GameLayouts.Normalize("FULL") == "Full" && GameLayouts.Normalize("weird") == "" && GameLayouts.Normalize(null) == "", "layout names cleaned up");
            Ok(GameLayouts.Shows(Stat.Fps, "Compact") && GameLayouts.Shows(Stat.Low01, "Compact") && GameLayouts.Shows(Stat.FrameTime, "Compact") && !GameLayouts.Shows(Stat.GpuTemp, "Compact"), "Compact keeps frame stats only");
            Ok(GameLayouts.Shows(Stat.GpuTemp, "Full") && GameLayouts.Shows(Stat.GpuTemp, ""), "Full / preset show everything on");
            Ok(!GameLayouts.Vertical("Compact", true) && GameLayouts.Vertical("Full", false) && GameLayouts.Vertical("", true) && !GameLayouts.Vertical("", false), "Compact is one row, Full stacks, otherwise the preset");
            var g = s.GetOrAddGame("eldenring.exe");
            g.Layout = "compact";
            var round = FizzSettings.FromJson(s.ToJson());
            Ok(GameLayouts.IsCompact(round.FindGame("eldenring.exe")), "per-game layout saved");
            var legacy = FizzSettings.FromJson("{\"Games\":[{\"Exe\":\"a.exe\",\"Hide\":true}]}");
            Ok(legacy.FindGame("a.exe").Layout == "" && legacy.FindGame("a.exe").Hide, "1.3.0 game rules load with the preset layout");
        }

        static void NewSettingsOff()
        {
            var s = FizzSettings.CreateDefault();
            Ok(!s.FrametimeGraph && !s.TempWarnings && s.SessionTracking && !s.AutoUpdateCheck && s.IgnoreApps.Count == 0, "2.0 extras start off, except session tracking (on from 2.0.2)");
            var old = FizzSettings.FromJson("{\"Mode\":\"Always\"}");
            Ok(!old.FrametimeGraph && !old.TempWarnings && old.SessionTracking && !old.AutoUpdateCheck && old.IgnoreApps != null, "a 1.3.0 file loads with them off, session tracking on");
            s.FrametimeGraph = s.TempWarnings = s.SessionTracking = s.AutoUpdateCheck = true;
            string json = s.ToJson().Replace(" ", "");
            Ok(json.Contains("\"frametimegraph\":true") && json.Contains("\"tempwarnings\":true") && json.Contains("\"sessiontracking\":true") &&
               json.Contains("\"autoupdatecheck\":true") && json.Contains("\"ignoreapps\""), "spec key names in settings.json");
            var back = FizzSettings.FromJson(json);
            Ok(back.FrametimeGraph && back.TempWarnings && back.SessionTracking && back.AutoUpdateCheck, "they round-trip");
        }

        // ---------- 3B ----------

        static SessionRecord Rec(string id, string game, DateTime started, float fps)
        {
            return new SessionRecord
            {
                Id = id, Game = game, StartedUtc = started, DurationS = 120, Finished = true,
                Summary = new SessionSummaryStats { AvgFps = fps, Low1 = fps * 0.7f, Low01 = fps * 0.5f, Smoothness = 98, Stutters = 3, MaxCpuTemp = 70, MaxGpuTemp = 66 },
                Points = new List<SessionPoint> { new SessionPoint { T = 0, Fps = fps, FrameMs = 1000f / fps }, new SessionPoint { T = 1, Fps = fps, FrameMs = 1000f / fps } }
            };
        }

        static void Store(string dir)
        {
            var store = new SessionStore(dir);
            int changed = 0;
            store.Changed += () => changed++;
            Ok(store.List().Count == 0, "missing folder: empty list, no crash");
            var t0 = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
            Ok(store.Save(Rec("a", "game.exe", t0, 100)), "save");
            Ok(Directory.GetFiles(dir, "*.tmp").Length == 0, "no temp file left behind");
            var a = store.Load("a");
            Ok(a != null && a.Game == "game.exe" && a.Points.Count == 2 && Near(a.Summary.Low01, 50, 0.01f), "load");
            var a2 = Rec("a", "game.exe", t0, 120);
            Ok(store.Save(a2) && Near(store.Load("a").Summary.AvgFps, 120, 0.01f) && store.List().Count == 1, "save over (atomic replace)");
            Ok(!store.Save(Rec("../evil", "x.exe", t0, 1)) && store.Load("..\\evil") == null, "ids can't leave the folder");
            File.WriteAllText(Path.Combine(dir, "broken.json"), "{not json");
            Ok(store.List().Count == 1, "a broken file is skipped");
            File.Delete(Path.Combine(dir, "broken.json"));

            for (int i = 0; i < 30; i++) store.Save(Rec("s" + i.ToString("00"), i % 2 == 0 ? "game.exe" : "other.exe", t0.AddHours(i + 1), 60 + i));
            Ok(store.List().Count == 31, "31 saved");
            Ok(store.Prune() == 6 && store.List().Count == SessionStore.Keep, "prune keeps the newest 25");
            var list = store.List();
            Ok(list[0].Id == "s29" && list.All(r => r.Id != "a"), "oldest ones went first, newest first in the list");
            Ok(SessionStore.SameGame(list, "GAME.exe").Count == list.Count(r => r.Game == "game.exe"), "same-game filter");

            var cmp = SessionStore.Compare(store.Load("s27"), store.Load("s29"));
            var avg = cmp.First(d => d.Name == "Avg FPS");
            Ok(Near(avg.Diff, 2f, 0.01f) && avg.HigherIsBetter, "compare: B minus A, higher FPS is better");
            Ok(cmp.Any(d => d.Name == "0.1% low") && !cmp.First(d => d.Name == "Stutters").HigherIsBetter, "compare covers lows and stutters");
            Ok(SessionStore.PerformanceNotes(store.Load("s29")).Count >= 1, "notes never empty");

            Ok(store.Delete("s29") && store.Load("s29") == null && !store.Delete("s29"), "delete one");
            int before = changed;
            Ok(store.ClearAll() == 24 && store.List().Count == 0 && changed > before, "clear all (and the page is told)");
        }

        static void Benchmarks(string dir)
        {
            var store = new SessionStore(dir);
            var bench = new SessionRecorder(store) { SaveInBackground = false };
            var t0 = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
            Func<DateTime, int, float, SessionRecord> run = (start, seconds, ms) =>
            {
                bench.StartRun(start, "game.exe");
                for (int s = 1; s <= seconds; s++)
                {
                    for (int f = 0; f < 20; f++) bench.AddFrame(ms);
                    bench.TickRun(start.AddSeconds(s));
                }
                return bench.StopRun(start.AddSeconds(seconds));
            };

            Ok(bench.StopRun(t0) == null, "stop with nothing running");
            Ok(run(t0, 3, 10) == null && store.List().Count == 0 && !bench.Recording, "a run under 5 s is not saved");
            var a = run(t0.AddMinutes(1), 10, 10);
            var b = run(t0.AddMinutes(2), 10, 8);
            Ok(a != null && a.Benchmark && a.Finished && a.DurationS == 10 && a.Summary.Frames == 200 && Near(a.Summary.AvgFps, 100, 0.5f), "a run records from the first second");
            Ok(store.Load(b.Id).Benchmark && a.Id != b.Id && b.Id.EndsWith("-bench"), "saved and marked as a benchmark");

            var all = store.List();
            Ok(SessionStore.PreviousBenchmark(all, b).Id == a.Id && SessionStore.PreviousBenchmark(all, a) == null, "compares with the run before");
            var res = FizzApp.BenchmarkResult(b, a);
            Ok(res.Length == 3 && res[0] == "125 avg" && res[2] == "+25 vs last", "result line");
            Ok(FizzApp.BenchmarkResult(a, null).Length == 2, "first run has nothing to compare with");

            for (int i = 0; i < 30; i++) store.Save(Rec("s" + i.ToString("00"), "game.exe", t0.AddHours(i + 1), 60));
            store.Prune();
            Ok(store.List().Count == SessionStore.Keep + 2 && store.Load(a.Id) != null, "everyday sessions don't push benchmarks out");

            Ok(FizzSettings.FromJson("{}").HotkeyBenchmark == "Ctrl+Alt+B", "benchmark shortcut default");
            Ok(FizzSettings.FromJson("{\"HotkeyPreset\":\"Ctrl+Alt+B\"}").HotkeyBenchmark == "None", "doesn't take a shortcut you already use");
        }

        static void Recorder(string dir)
        {
            var store = new SessionStore(dir);
            var rec = new SessionRecorder(store) { SaveInBackground = false };
            var t = new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);
            rec.OnTick(t, "game.exe", true);
            Ok(!rec.Recording && store.List().Count == 0, "off by default: nothing happens");
            rec.Enabled = true;

            // focus for 59 s: not yet
            for (int s = 0; s < 59; s++) { Feed(rec, 60); rec.OnTick(t.AddSeconds(s), "game.exe", true); }
            Ok(!rec.Recording && store.List().Count == 0, "not recording before 60 s of focus");
            // a different game resets the warm-up
            rec.OnTick(t.AddSeconds(59), "other.exe", true);
            Ok(!rec.Recording, "switching games restarts the 60 s");
            var t2 = t.AddSeconds(60);
            for (int s = 0; s <= 60; s++) { Feed(rec, 100); rec.OnTick(t2.AddSeconds(s), "game.exe", true); }
            Ok(rec.Recording && rec.CurrentGame == "game.exe", "recording after 60 s of focus");
            Ok(store.List().Count == 1 && !store.List()[0].Finished, "first save right away, marked unfinished");

            // 40 s more of play crosses a 30 s flush
            for (int s = 61; s <= 100; s++) { Feed(rec, 100); rec.OnTick(t2.AddSeconds(s), "game.exe", true); }
            var mid = store.List()[0];
            Ok(mid.Points.Count >= 80 && !mid.Finished, "flushed every 30 s while playing (" + mid.Points.Count + " points)");

            // alt-tab away: keeps going for 59 s, ends at 60 s
            for (int s = 101; s < 160; s++) rec.OnTick(t2.AddSeconds(s), null, true);
            Ok(rec.Recording, "still recording 59 s after leaving the game");
            rec.OnTick(t2.AddSeconds(161), null, true);
            Ok(!rec.Recording, "ends 60 s after leaving the game");
            var done = store.List()[0];
            Ok(done.Finished && Near(done.Summary.AvgFps, 100f, 0.5f) && done.Points.All(p => p.T >= 0), "saved summary (" + done.Summary.AvgFps + " fps)");
            Ok(Near(done.Summary.Low01, 100f, 1f) && done.Summary.Stutters == 0, "steady frames: no stutters");

            // closing Fizz mid-session saves it
            var t3 = t2.AddHours(1);
            for (int s = 0; s <= 62; s++) { Feed(rec, 50); rec.OnTick(t3.AddSeconds(s), "next.exe", true); }
            Ok(rec.Recording, "second session recording");
            rec.Shutdown(t3.AddSeconds(63));
            Ok(!rec.Recording && store.List().Count == 2 && store.List()[0].Finished, "shutdown finishes and saves it");

            // the game closing ends it right away
            var t4 = t3.AddHours(1);
            for (int s = 0; s <= 61; s++) { Feed(rec, 60); rec.OnTick(t4.AddSeconds(s), "g3.exe", true); }
            rec.OnTick(t4.AddSeconds(62), "g3.exe", false);
            Ok(!rec.Recording && store.List().Count == 3, "game exit ends the session");

            rec.Enabled = false;
            rec.OnTick(t4.AddSeconds(200), "g3.exe", true);
            Ok(!rec.Recording, "turning it off stops everything");
        }

        static void Feed(SessionRecorder rec, int fps)
        {
            float ms = 1000f / fps;
            for (int i = 0; i < fps; i++) rec.AddFrame(ms);
            rec.AddSample(new Snapshot { CpuTemp = 60, GpuTemp = 55, CpuLoad = 30, GpuLoad = 80, VramUsedMb = 4000, VramTotalMb = 8000, RamUsedMb = 9000 });
        }

        static void Export(string dir)
        {
            string text = "Log at C:\\Users\\Pingo\\AppData\\Roaming\\Fizz and D:/Users/someone/x, user Pingo, PingoX stays";
            string clean = DiagnosticExport.Sanitize(text, "C:\\Users\\Pingo", "Pingo");
            Ok(!clean.Contains("\\Pingo") && !clean.Contains("someone") && clean.Contains("%USERPROFILE%") && clean.Contains("<user>"), "user name and profile paths scrubbed");
            Ok(clean.Contains("PingoX"), "only the whole name is replaced");
            Ok(DiagnosticExport.FileName("Elden Ring.exe", new DateTime(2026, 12, 10, 9, 5, 0)) == "Fizz-Diagnostic-Elden_Ring-20261210-0905.zip", "safe zip name");

            var r = Rec("x", "C:\\Users\\Pingo\\game.exe", DateTime.UtcNow, 90);
            var info = new DiagnosticInfo { CpuName = "Test CPU", GpuName = "Test GPU", OsBuild = "Windows 11 build 26100", FizzVersion = "2.0.0" };
            info.Settings.Add(new KeyValuePair<string, string>("Log", "C:\\Users\\Pingo\\AppData\\Roaming\\Fizz"));
            string path = DiagnosticExport.Export(r, info, dir, "C:\\Users\\Pingo", "Pingo");
            Ok(File.Exists(path) && Directory.GetFiles(dir, "*.tmp").Length == 0, "zip written, no temp file");
            using (var zip = new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read))
            {
                var names = zip.Entries.Select(e => e.FullName).OrderBy(n => n).ToArray();
                Ok(names.SequenceEqual(new[] { "summary.txt", "timeline.csv" }), "zip holds summary.txt and timeline.csv");
                string all = "";
                foreach (var e in zip.Entries) using (var sr = new StreamReader(e.Open(), Encoding.UTF8)) all += sr.ReadToEnd();
                Ok(!all.Contains("Pingo") && all.Contains("Test GPU"), "nothing personal inside, hardware info kept");
                Ok(!all.Contains("\u2014"), "no em dashes in the export");
            }
        }

        // ---------- 3C ----------

        static void Versions()
        {
            Version v;
            Ok(Updater.TryParseVersion("v2.0.1", out v) && v == new Version(2, 0, 1), "tag v2.0.1");
            Ok(Updater.TryParseVersion("Fizz 2.1", out v) && v == new Version(2, 1, 0), "2.1 = 2.1.0");
            Ok(!Updater.TryParseVersion("latest", out v) && !Updater.TryParseVersion(null, out v), "no version in text");
            var cur = new Version(2, 0, 0);
            Ok(Updater.IsNewer("v2.0.1", cur) && Updater.IsNewer("2.1.0", cur) && Updater.IsNewer("v10.0.0", cur), "newer versions");
            Ok(!Updater.IsNewer("v2.0.0", cur) && !Updater.IsNewer("1.9.9", cur) && !Updater.IsNewer("garbage", cur), "same, older or junk: no update");
            Ok(Updater.Current.Major == 2 && Updater.Current.Minor == 1, "this build is 2.1 (" + Updater.Current + ")");
            Ok(Updater.LatestUrl == "https://api.github.com/repos/iiiPingo/Fizz/releases/latest", "GitHub latest-release endpoint");
        }

        static void Release()
        {
            string json = "{\"tag_name\":\"v2.0.1\",\"name\":\"Fizz 2.0.1\",\"body\":\"## Fixes\\n- **Faster** start \\u2014 really\\n- See [notes](https://x.y)\",\"html_url\":\"https://github.com/iiiPingo/Fizz/releases/tag/v2.0.1\"," +
                          "\"assets\":[{\"name\":\"source.tar.gz\",\"browser_download_url\":\"https://e/1\",\"size\":5},{\"name\":\"Fizz-2.0.1.zip\",\"browser_download_url\":\"https://e/2\",\"size\":1234}]}";
            var r = Updater.ParseRelease(json);
            Ok(r != null && r.Tag == "v2.0.1" && r.ZipName == "Fizz-2.0.1.zip" && r.ZipUrl == "https://e/2" && r.ZipSize == 1234, "picks the Fizz zip asset");
            Ok(Updater.ParseRelease("{oops") == null && Updater.ParseRelease("") == null && Updater.ParseRelease("{\"name\":\"x\"}") == null, "bad replies: null, no crash");
            string notes = UpdateDialog.CleanNotes(r.Body);
            Ok(notes.Contains("Fixes") && notes.Contains("• Faster start") && notes.Contains("notes") && !notes.Contains("**") && !notes.Contains("https://x.y"), "release notes shown as plain text");
            Ok(!notes.Contains("\u2014"), "no em dashes in what's new");
        }

        static string MakeZip(string path, params string[] entries)
        {
            if (File.Exists(path)) File.Delete(path);
            using (var fs = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                foreach (var e in entries)
                    using (var w = new StreamWriter(zip.CreateEntry(e).Open())) w.Write("new " + e);
            return path;
        }

        static void Install(string dir)
        {
            string app = Path.Combine(dir, "app"), dl = Path.Combine(dir, "dl");
            Directory.CreateDirectory(app); Directory.CreateDirectory(dl);
            File.WriteAllText(Path.Combine(app, "Fizz.exe"), "old exe");
            File.WriteAllText(Path.Combine(app, "keep.txt"), "mine");
            string err, exe;

            Ok(!Updater.ValidateZip(MakeZip(Path.Combine(dl, "evil.zip"), "Fizz.exe", "../escape.txt"), out err) && err != null, "a zip with ../ paths is refused");
            Ok(!Updater.ValidateZip(MakeZip(Path.Combine(dl, "noexe.zip"), "readme.txt"), out err), "a zip without Fizz.exe is refused");
            File.WriteAllText(Path.Combine(dl, "junk.zip"), "not a zip");
            Ok(!Updater.ValidateZip(Path.Combine(dl, "junk.zip"), out err), "a damaged zip is refused");
            Ok(!Updater.Apply(Path.Combine(dl, "evil.zip"), app, out exe, out err) && File.ReadAllText(Path.Combine(app, "Fizz.exe")) == "old exe", "a refused zip changes nothing");

            string good = MakeZip(Path.Combine(dl, "good.zip"), "Fizz/Fizz.exe", "Fizz/tools/PresentMon.exe", "Fizz/README.txt");
            Ok(Updater.ValidateZip(good, out err), "zip with a Fizz/ folder is fine");
            Ok(Updater.Apply(good, app, out exe, out err), "update applied (" + err + ")");
            Ok(exe == Path.Combine(Path.GetFullPath(app), "Fizz.exe") && File.ReadAllText(exe) == "new Fizz/Fizz.exe", "new exe in place");
            Ok(File.Exists(Path.Combine(app, "tools", "PresentMon.exe")) && File.ReadAllText(Path.Combine(app, "keep.txt")) == "mine", "new files added, your other files kept");
            Ok(File.Exists(Path.Combine(app, "update.backup", "Fizz.exe.old")), "old exe kept as a backup until next start");
            Ok(!Directory.Exists(Path.Combine(app, "update.staging")), "staging folder cleaned up");
            Updater.CleanupOldBackups(app);
            Ok(!Directory.Exists(Path.Combine(app, "update.backup")), "backup removed on the next start");

            // rollback: a folder sitting where a file must go makes the copy fail halfway
            File.WriteAllText(Path.Combine(app, "Fizz.exe"), "v2 exe");
            Directory.CreateDirectory(Path.Combine(app, "zzz.dll"));
            string bad = MakeZip(Path.Combine(dl, "bad.zip"), "Fizz.exe", "aaa.dll", "zzz.dll");
            Ok(!Updater.Apply(bad, app, out exe, out err) && exe == null && err != null && err.Contains("old files back"), "a failed install reports it");
            Ok(File.ReadAllText(Path.Combine(app, "Fizz.exe")) == "v2 exe" && !File.Exists(Path.Combine(app, "aaa.dll")), "rolled back: old exe restored, new files removed");
        }
    }
}
