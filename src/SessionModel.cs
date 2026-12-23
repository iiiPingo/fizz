using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Fizz
{
    /// <summary>One downsampled 1-second point of a recorded session. NaN = no reading that second.</summary>
    [DataContract]
    internal sealed class SessionPoint
    {
        [DataMember(Order = 1)] public int T;                       // seconds since the session started
        [DataMember(Order = 2)] public float Fps = float.NaN;
        [DataMember(Order = 3)] public float FrameMs = float.NaN;   // average frametime that second
        [DataMember(Order = 4)] public float MaxFrameMs = float.NaN; // worst frame that second (spike chart)
        [DataMember(Order = 5)] public float CpuTemp = float.NaN;
        [DataMember(Order = 6)] public float GpuTemp = float.NaN;
        [DataMember(Order = 7)] public float CpuLoad = float.NaN;
        [DataMember(Order = 8)] public float GpuLoad = float.NaN;
        [DataMember(Order = 9)] public float VramMb = float.NaN;
        [DataMember(Order = 10)] public float RamMb = float.NaN;
        [DataMember(Order = 11)] public float PowerW = float.NaN;   // CPU + GPU package power when known
    }

    /// <summary>Whole-session numbers, computed from every frame (not just the 1 s points).</summary>
    [DataContract]
    internal sealed class SessionSummaryStats
    {
        [DataMember(Order = 1)] public long Frames;
        [DataMember(Order = 2)] public float AvgFps = float.NaN;
        [DataMember(Order = 3)] public float Low1 = float.NaN;
        [DataMember(Order = 4)] public float Low01 = float.NaN;
        [DataMember(Order = 5)] public float Smoothness = float.NaN; // % of frames within 2x the median frametime
        [DataMember(Order = 6)] public int Stutters;                 // frames over 2x the median frametime
        [DataMember(Order = 7)] public float AvgFrameMs = float.NaN;
        [DataMember(Order = 8)] public float PeakFrameMs = float.NaN;
        [DataMember(Order = 9)] public float MaxCpuTemp = float.NaN;
        [DataMember(Order = 10)] public float MaxGpuTemp = float.NaN;
        [DataMember(Order = 11)] public float AvgCpuLoad = float.NaN;
        [DataMember(Order = 12)] public float PeakCpuLoad = float.NaN;
        [DataMember(Order = 13)] public float AvgGpuLoad = float.NaN;
        [DataMember(Order = 14)] public float PeakGpuLoad = float.NaN;
        [DataMember(Order = 15)] public float PeakVramMb = float.NaN;
        [DataMember(Order = 16)] public float VramTotalMb = float.NaN;
        [DataMember(Order = 17)] public float PeakRamMb = float.NaN;
        [DataMember(Order = 18)] public float AvgPowerW = float.NaN;
        [DataMember(Order = 19)] public float PeakPowerW = float.NaN;
    }

    /// <summary>One saved session file (%APPDATA%\Fizz\sessions\*.json).</summary>
    [DataContract]
    internal sealed class SessionRecord
    {
        [DataMember(Order = 1)] public int Version = 1;
        [DataMember(Order = 2)] public string Id = "";          // file name without extension, e.g. "20261210-183005-eldenring"
        [DataMember(Order = 3)] public string Game = "";        // exe name, e.g. "eldenring.exe"
        [DataMember(Order = 4)] public DateTime StartedUtc;
        [DataMember(Order = 5)] public int DurationS;
        [DataMember(Order = 6)] public bool Finished;           // false while it's still being recorded (or after a crash)
        [DataMember(Order = 7)] public SessionSummaryStats Summary = new SessionSummaryStats();
        [DataMember(Order = 8)] public List<SessionPoint> Points = new List<SessionPoint>();
        [DataMember(Order = 9)] public List<int> WorstStutterSeconds = new List<int>(); // up to 10, worst first (T values)
        [DataMember(Order = 10)] public bool Benchmark;        // recorded with the benchmark hotkey, start to stop

        /// <summary>Game name without ".exe", for display.</summary>
        public string GameLabel
        {
            get
            {
                string g = Game ?? "";
                return g.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? g.Substring(0, g.Length - 4) : g;
            }
        }
    }

    /// <summary>Side-by-side difference of two runs of the same game: B minus A (positive = B is higher).</summary>
    internal sealed class SessionDelta
    {
        public string Name;   // "Avg FPS", "1% low", ...
        public float A, B;
        public float Diff { get { return float.IsNaN(A) || float.IsNaN(B) ? float.NaN : B - A; } }
        public bool HigherIsBetter;
    }
}
