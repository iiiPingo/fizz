using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace Fizz
{
    /// <summary>Saved sessions on disk (one JSON file each). Atomic writes, keeps the newest 25 sessions and the newest 25 benchmark runs. Never throws.</summary>
    internal sealed class SessionStore
    {
        public const int Keep = 25;
        public string Dir { get; private set; }
        public event Action Changed;
        static readonly DataContractJsonSerializer Json = new DataContractJsonSerializer(typeof(SessionRecord));

        public SessionStore(string dir) { Dir = dir; }

        string PathOf(string id) { return Path.Combine(Dir, id + ".json"); }

        void Raise() { try { var c = Changed; if (c != null) c(); } catch (Exception ex) { Log.Error("SessionStore.Changed", ex); } }

        public List<SessionRecord> List()
        {
            var list = new List<SessionRecord>();
            try
            {
                if (!Directory.Exists(Dir)) return list;
                foreach (var f in Directory.GetFiles(Dir, "*.json"))
                {
                    var r = Read(f);
                    if (r != null) list.Add(r);
                }
            }
            catch (Exception ex) { Log.Error("SessionStore.List", ex); }
            list.Sort((a, b) => b.StartedUtc.CompareTo(a.StartedUtc));
            return list;
        }

        public SessionRecord Load(string id)
        {
            if (!ValidId(id)) return null;
            string p = PathOf(id);
            return File.Exists(p) ? Read(p) : null;
        }

        static SessionRecord Read(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var r = (SessionRecord)Json.ReadObject(fs);
                    if (r == null) return null;
                    if (r.Summary == null) r.Summary = new SessionSummaryStats();
                    if (r.Points == null) r.Points = new List<SessionPoint>();
                    if (r.WorstStutterSeconds == null) r.WorstStutterSeconds = new List<int>();
                    r.Id = Path.GetFileNameWithoutExtension(path);
                    return r;
                }
            }
            catch (Exception ex) { Log.Error("SessionStore.Read", ex); return null; }
        }

        static bool ValidId(string id)
        {
            return !string.IsNullOrEmpty(id) && id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && id != "." && id != "..";
        }

        public bool Save(SessionRecord r)
        {
            if (r == null || !ValidId(r.Id)) return false;
            string path = PathOf(r.Id), tmp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Dir);
                byte[] data;
                using (var ms = new MemoryStream())
                {
                    Json.WriteObject(ms, r); // UTF-8, no BOM
                    data = ms.ToArray();
                }
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        File.WriteAllBytes(tmp, data);
                        if (File.Exists(path)) File.Replace(tmp, path, null);
                        else File.Move(tmp, path);
                        break;
                    }
                    catch (IOException) when (attempt < 4) { Thread.Sleep(50); }
                }
                Raise();
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("SessionStore.Save", ex);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return false;
            }
        }

        public int Prune()
        {
            int deleted = 0;
            try
            {
                var all = List();
                int sessions = 0, runs = 0; // counted apart, so everyday play never pushes a benchmark out
                foreach (var r in all)
                    if ((r.Benchmark ? ++runs : ++sessions) > Keep && DeleteFile(r.Id)) deleted++;
            }
            catch (Exception ex) { Log.Error("SessionStore.Prune", ex); }
            if (deleted > 0) Raise();
            return deleted;
        }

        bool DeleteFile(string id)
        {
            if (!ValidId(id)) return false;
            try
            {
                string p = PathOf(id);
                if (!File.Exists(p)) return false;
                File.Delete(p);
                return true;
            }
            catch (Exception ex) { Log.Error("SessionStore.Delete", ex); return false; }
        }

        public bool Delete(string id)
        {
            bool ok = DeleteFile(id);
            if (ok) Raise();
            return ok;
        }

        public int ClearAll()
        {
            int n = 0;
            try
            {
                if (Directory.Exists(Dir))
                {
                    foreach (var f in Directory.GetFiles(Dir, "*.json")) { try { File.Delete(f); n++; } catch (Exception ex) { Log.Error("SessionStore.Clear", ex); } }
                    foreach (var f in Directory.GetFiles(Dir, "*.json.tmp")) { try { File.Delete(f); } catch { } }
                }
            }
            catch (Exception ex) { Log.Error("SessionStore.ClearAll", ex); }
            Raise();
            return n;
        }

        // ---------- analysis ----------

        public static List<SessionRecord> SameGame(IEnumerable<SessionRecord> all, string game)
        {
            var l = new List<SessionRecord>();
            if (all == null || string.IsNullOrEmpty(game)) return l;
            foreach (var r in all) if (r != null && string.Equals(r.Game, game, StringComparison.OrdinalIgnoreCase)) l.Add(r);
            return l;
        }

        /// <summary>The benchmark run of the same game recorded just before <paramref name="r"/>, or null.</summary>
        public static SessionRecord PreviousBenchmark(IEnumerable<SessionRecord> all, SessionRecord r)
        {
            SessionRecord best = null;
            if (r == null) return null;
            foreach (var x in SameGame(all, r.Game))
                if (x.Benchmark && x.Id != r.Id && x.StartedUtc < r.StartedUtc && (best == null || x.StartedUtc > best.StartedUtc)) best = x;
            return best;
        }

        public static List<SessionDelta> Compare(SessionRecord a, SessionRecord b)
        {
            var sa = a != null && a.Summary != null ? a.Summary : new SessionSummaryStats();
            var sb = b != null && b.Summary != null ? b.Summary : new SessionSummaryStats();
            return new List<SessionDelta>
            {
                D("Avg FPS", sa.AvgFps, sb.AvgFps, true),
                D("1% low", sa.Low1, sb.Low1, true),
                D("0.1% low", sa.Low01, sb.Low01, true),
                D("Smoothness %", sa.Smoothness, sb.Smoothness, true),
                D("Stutters", sa.Stutters, sb.Stutters, false),
                D("Max CPU temp", sa.MaxCpuTemp, sb.MaxCpuTemp, false),
                D("Max GPU temp", sa.MaxGpuTemp, sb.MaxGpuTemp, false),
                D("Peak VRAM MB", sa.PeakVramMb, sb.PeakVramMb, false),
            };
        }

        static SessionDelta D(string name, float a, float b, bool higherBetter)
        {
            return new SessionDelta { Name = name, A = a, B = b, HigherIsBetter = higherBetter };
        }

        public static List<string> PerformanceNotes(SessionRecord r)
        {
            var notes = new List<string>();
            var s = r != null ? r.Summary : null;
            if (s != null)
            {
                if (!float.IsNaN(s.MaxCpuTemp) && s.MaxCpuTemp >= 88)
                    notes.Add("Your CPU hit " + Whole(s.MaxCpuTemp) + "°C. That's hot enough to slow it down; check cooling and dust.");
                if (!float.IsNaN(s.MaxGpuTemp) && s.MaxGpuTemp >= 88)
                    notes.Add("Your GPU hit " + Whole(s.MaxGpuTemp) + "°C. That's hot enough to slow it down; check airflow and fan curves.");
                if (!float.IsNaN(s.PeakVramMb) && !float.IsNaN(s.VramTotalMb) && s.VramTotalMb > 0 && s.PeakVramMb >= 0.92f * s.VramTotalMb)
                    notes.Add("Video memory was nearly full (" + Whole(s.PeakVramMb * 100f / s.VramTotalMb) + "%). Lower texture quality to avoid hitches.");
                double minutes = Math.Max(1.0, r.DurationS / 60.0);
                if (s.Stutters > minutes && !float.IsNaN(s.Smoothness) && s.Smoothness < 97)
                    notes.Add("Frequent stutters (" + s.Stutters + " spikes). Try capping FPS a bit below your average, or closing background apps.");
            }
            if (notes.Count == 0) notes.Add("No obvious bottlenecks detected.");
            return notes;
        }

        static string Whole(float v) { return Math.Round(v).ToString("0", CultureInfo.InvariantCulture); }
    }

    /// <summary>
    /// Turns a focused game into a recorded session: starts after 60 s of focus, ends when the game closes or has been
    /// unfocused for 60 s. 1 point per second, flushed every 30 s. Off by default; does nothing when off.
    /// </summary>
    internal sealed class SessionRecorder
    {
        public const int StartAfterS = 60, EndAfterS = 60, FlushEveryS = 30;
        const int MaxPoints = 21600; // 6 h

        readonly SessionStore store;
        readonly object gate = new object();
        public bool Enabled;
        /// <summary>Saves on a worker thread (default). Tests turn it off for determinism.</summary>
        public bool SaveInBackground = true;

        // focus tracking (OnTick thread)
        string candidate;
        DateTime candidateSinceUtc, lastFocusedUtc, lastFlushUtc;

        // current (pending or recording) session; guarded by gate
        SessionRecord rec;
        bool recording;
        readonly Histogram hist = new Histogram();
        int lastT = -1;
        int secFrames;
        double secSumMs;
        float secMaxMs = float.NaN;
        float sCpuTemp = float.NaN, sGpuTemp = float.NaN, sCpuLoad = float.NaN, sGpuLoad = float.NaN, sVram = float.NaN, sVramTotal = float.NaN,
            sRam = float.NaN, sPower = float.NaN;
        // running aggregates (keep updating after the point cap)
        float maxCpuT = float.NaN, maxGpuT = float.NaN, peakCpuL = float.NaN, peakGpuL = float.NaN, peakVram = float.NaN, peakRam = float.NaN, peakPower = float.NaN;
        double sumCpuL, sumGpuL, sumPower;
        int nCpuL, nGpuL, nPower;

        public SessionRecorder(SessionStore store) { this.store = store; }

        // ---------- benchmark runs (hotkey): no warm-up, start and stop by hand ----------

        public const int MinRunS = 5, MinRunFrames = 30, MaxRunS = 30 * 60;

        public void StartRun(DateTime utcNow, string exe)
        {
            if (string.IsNullOrEmpty(exe)) return;
            BeginCandidate(exe, utcNow);
            lock (gate) { rec.Benchmark = true; rec.Id += "-bench"; recording = true; }
            lastFlushUtc = utcNow;
            Log.Info("Benchmark started: " + exe);
        }

        /// <summary>Call about once a second while a run is recording.</summary>
        public void TickRun(DateTime utcNow)
        {
            if (!Recording) return;
            EmitPoints(utcNow);
            if ((utcNow - lastFlushUtc).TotalSeconds >= FlushEveryS) { lastFlushUtc = utcNow; Flush(false); }
        }

        /// <summary>Ends the run and saves it. Null when there was none, or it was too short to mean anything.</summary>
        public SessionRecord StopRun(DateTime utcNow)
        {
            if (!Recording) return null;
            EmitPoints(utcNow);
            SessionRecord copy = null;
            lock (gate) if (rec.DurationS >= MinRunS && hist.Count >= MinRunFrames) copy = SnapshotLocked(true);
            Drop();
            if (copy == null || !store.Save(copy)) return null;
            store.Prune();
            Log.Info("Benchmark saved: " + copy.Game + ", " + copy.DurationS + " s");
            return copy;
        }

        public bool Recording { get { lock (gate) return recording; } }
        public string CurrentGame { get { lock (gate) return recording && rec != null ? rec.Game : null; } }

        public void OnTick(DateTime utcNow, string focusedGameExe, bool gameAlive)
        {
            try
            {
                if (!Enabled)
                {
                    if (rec != null) { if (Recording) Finish(utcNow); else Drop(); }
                    candidate = null;
                    return;
                }
                string exe = string.IsNullOrEmpty(focusedGameExe) ? null : focusedGameExe;

                if (Recording)
                {
                    string game = CurrentGame;
                    bool same = exe != null && string.Equals(exe, game, StringComparison.OrdinalIgnoreCase);
                    if (same && gameAlive) lastFocusedUtc = utcNow;
                    EmitPoints(utcNow);
                    bool gameGone = same && !gameAlive;
                    if (gameGone || (utcNow - lastFocusedUtc).TotalSeconds >= EndAfterS)
                    {
                        Finish(utcNow);
                        candidate = null;
                        if (!gameGone && exe != null) BeginCandidate(exe, utcNow);
                        return;
                    }
                    if ((utcNow - lastFlushUtc).TotalSeconds >= FlushEveryS) { lastFlushUtc = utcNow; Flush(false); }
                    return;
                }

                // warming up: same exe focused long enough?
                if (exe == null || !gameAlive) { if (candidate != null) { candidate = null; Drop(); } return; }
                if (candidate == null || !string.Equals(candidate, exe, StringComparison.OrdinalIgnoreCase)) { BeginCandidate(exe, utcNow); return; }
                EmitPoints(utcNow);
                if ((utcNow - candidateSinceUtc).TotalSeconds >= StartAfterS)
                {
                    lock (gate) recording = true;
                    lastFocusedUtc = utcNow;
                    lastFlushUtc = utcNow;
                    Log.Info("Session recording: " + exe);
                    Flush(false);
                }
            }
            catch (Exception ex) { Log.Error("SessionRecorder.OnTick", ex); }
        }

        void BeginCandidate(string exe, DateTime utcNow)
        {
            Drop();
            candidate = exe;
            candidateSinceUtc = utcNow;
            var local = utcNow.ToLocalTime();
            lock (gate)
            {
                rec = new SessionRecord { Game = exe, StartedUtc = utcNow, Id = local.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + SafeId(exe) };
                recording = false;
                ResetAccumulators();
            }
        }

        static string SafeId(string exe)
        {
            string g = exe ?? "";
            if (g.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) g = g.Substring(0, g.Length - 4);
            var sb = new StringBuilder();
            foreach (char c in g) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.' ? c : '_');
            if (sb.Length == 0) sb.Append("game");
            return sb.Length > 40 ? sb.ToString(0, 40) : sb.ToString();
        }

        void Drop() { lock (gate) { rec = null; recording = false; ResetAccumulators(); } }

        void ResetAccumulators()
        {
            hist.Clear();
            lastT = -1; secFrames = 0; secSumMs = 0; secMaxMs = float.NaN;
            sCpuTemp = sGpuTemp = sCpuLoad = sGpuLoad = sVram = sVramTotal = sRam = sPower = float.NaN;
            maxCpuT = maxGpuT = peakCpuL = peakGpuL = peakVram = peakRam = peakPower = float.NaN;
            sumCpuL = sumGpuL = sumPower = 0; nCpuL = nGpuL = nPower = 0;
        }

        public void AddFrame(float ms)
        {
            if (float.IsNaN(ms) || ms <= 0) return;
            lock (gate)
            {
                if (rec == null) return;
                hist.Add(ms);
                secFrames++; secSumMs += ms;
                if (float.IsNaN(secMaxMs) || ms > secMaxMs) secMaxMs = ms;
            }
        }

        public void AddSample(Snapshot s)
        {
            if (s == null) return;
            lock (gate)
            {
                if (rec == null) return;
                sCpuTemp = s.CpuTemp; sGpuTemp = s.GpuTemp; sCpuLoad = s.CpuLoad; sGpuLoad = s.GpuLoad;
                sVram = s.VramUsedMb; sRam = s.RamUsedMb;
                if (!float.IsNaN(s.VramTotalMb) && s.VramTotalMb > 0) sVramTotal = s.VramTotalMb;
                bool c = !float.IsNaN(s.CpuPower), g = !float.IsNaN(s.GpuPower);
                sPower = c || g ? (c ? s.CpuPower : 0) + (g ? s.GpuPower : 0) : float.NaN;
            }
        }

        void EmitPoints(DateTime utcNow)
        {
            lock (gate)
            {
                if (rec == null) return;
                int t = (int)Math.Floor((utcNow - rec.StartedUtc).TotalSeconds);
                if (t <= lastT || t < 0) return;
                lastT = t;
                var p = new SessionPoint
                {
                    T = t,
                    Fps = secFrames > 0 && secSumMs > 0 ? (float)(1000.0 * secFrames / secSumMs) : float.NaN,
                    FrameMs = secFrames > 0 ? (float)(secSumMs / secFrames) : float.NaN,
                    MaxFrameMs = secMaxMs,
                    CpuTemp = sCpuTemp, GpuTemp = sGpuTemp, CpuLoad = sCpuLoad, GpuLoad = sGpuLoad,
                    VramMb = sVram, RamMb = sRam, PowerW = sPower
                };
                secFrames = 0; secSumMs = 0; secMaxMs = float.NaN;
                Max(ref maxCpuT, p.CpuTemp); Max(ref maxGpuT, p.GpuTemp);
                Max(ref peakCpuL, p.CpuLoad); Max(ref peakGpuL, p.GpuLoad);
                Max(ref peakVram, p.VramMb); Max(ref peakRam, p.RamMb); Max(ref peakPower, p.PowerW);
                if (!float.IsNaN(p.CpuLoad)) { sumCpuL += p.CpuLoad; nCpuL++; }
                if (!float.IsNaN(p.GpuLoad)) { sumGpuL += p.GpuLoad; nGpuL++; }
                if (!float.IsNaN(p.PowerW)) { sumPower += p.PowerW; nPower++; }
                if (rec.Points.Count < MaxPoints) rec.Points.Add(p);
                rec.DurationS = t;
            }
        }

        static void Max(ref float m, float v) { if (!float.IsNaN(v) && (float.IsNaN(m) || v > m)) m = v; }

        /// <summary>Builds the summary and a copy of the record that's safe to serialize outside the lock.</summary>
        SessionRecord SnapshotLocked(bool finished)
        {
            var s = new SessionSummaryStats
            {
                Frames = hist.Count, AvgFps = hist.AvgFps, Low1 = hist.LowFps(0.01), Low01 = hist.LowFps(0.001),
                AvgFrameMs = hist.Count > 0 ? (float)(hist.TotalMs / hist.Count) : float.NaN, PeakFrameMs = hist.MaxMs,
                MaxCpuTemp = maxCpuT, MaxGpuTemp = maxGpuT,
                AvgCpuLoad = nCpuL > 0 ? (float)(sumCpuL / nCpuL) : float.NaN, PeakCpuLoad = peakCpuL,
                AvgGpuLoad = nGpuL > 0 ? (float)(sumGpuL / nGpuL) : float.NaN, PeakGpuLoad = peakGpuL,
                PeakVramMb = peakVram, VramTotalMb = sVramTotal, PeakRamMb = peakRam,
                AvgPowerW = nPower > 0 ? (float)(sumPower / nPower) : float.NaN, PeakPowerW = peakPower
            };
            float median = hist.Median();
            if (hist.Count > 0 && !float.IsNaN(median))
            {
                s.Stutters = hist.CountAbove(2f * median);
                s.Smoothness = 100f * (hist.Count - s.Stutters) / hist.Count;
            }
            var worst = new List<int>();
            if (!float.IsNaN(median))
            {
                float limit = 2f * median;
                foreach (var p in rec.Points.Where(x => !float.IsNaN(x.MaxFrameMs) && x.MaxFrameMs > limit).OrderByDescending(x => x.MaxFrameMs).ThenBy(x => x.T).Take(10))
                    worst.Add(p.T);
            }
            rec.Summary = s;
            rec.WorstStutterSeconds = worst;
            rec.Finished = finished;
            return new SessionRecord
            {
                Version = rec.Version, Id = rec.Id, Game = rec.Game, Benchmark = rec.Benchmark, StartedUtc = rec.StartedUtc, DurationS = rec.DurationS, Finished = finished,
                Summary = s, Points = new List<SessionPoint>(rec.Points), WorstStutterSeconds = worst
            };
        }

        void Flush(bool finished)
        {
            SessionRecord copy;
            lock (gate)
            {
                if (rec == null || !recording) return;
                copy = SnapshotLocked(finished);
            }
            if (SaveInBackground && !finished) ThreadPool.QueueUserWorkItem(_ => store.Save(copy));
            else store.Save(copy);
        }

        void Finish(DateTime utcNow)
        {
            EmitPoints(utcNow);
            bool was;
            lock (gate) was = recording;
            if (was)
            {
                Flush(true);
                Log.Info("Session saved: " + CurrentGame);
                store.Prune();
            }
            Drop();
        }

        /// <summary>Fizz is closing: finish and save the current session (synchronously).</summary>
        public void Shutdown(DateTime utcNow)
        {
            try { if (rec != null) { if (Recording) Finish(utcNow); else Drop(); } candidate = null; }
            catch (Exception ex) { Log.Error("SessionRecorder.Shutdown", ex); }
        }
    }
}
