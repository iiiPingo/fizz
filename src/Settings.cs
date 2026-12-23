using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Fizz
{
    [DataContract]
    internal sealed class StatItem
    {
        [DataMember(Order = 1)] public string Id;
        [DataMember(Order = 2)] public bool On;
        [DataMember(Order = 3)] public bool Label = true;
        [DataMember(Order = 4)] public bool Unit = true;

        public StatItem Clone() { return new StatItem { Id = Id, On = On, Label = Label, Unit = Unit }; }
    }

    [DataContract]
    internal sealed class Preset
    {
        [DataMember(Order = 1)] public string Name;
        [DataMember(Order = 2)] public string Layout = "Vertical";     // Vertical (default) | Horizontal
        [DataMember(Order = 3)] public float FontSize = 10.5f;          // points at 100% scaling
        [DataMember(Order = 4)] public int Opacity = 95;                // whole overlay, 20..100 %
        [DataMember(Order = 5)] public bool Background = true;
        [DataMember(Order = 6)] public string Accent = "#FF5C9E";
        [DataMember(Order = 7)] public List<StatItem> Items = new List<StatItem>();

        public bool Vertical { get { return string.Equals(Layout, "Vertical", StringComparison.OrdinalIgnoreCase); } }

        public Preset Clone(string newName)
        {
            var p = new Preset { Name = newName, Layout = Layout, FontSize = FontSize, Opacity = Opacity, Background = Background, Accent = Accent };
            foreach (var i in Items) p.Items.Add(i.Clone());
            return p;
        }
    }

    [DataContract]
    internal sealed class ThresholdSetting
    {
        [DataMember(Order = 1)] public string Id;
        [DataMember(Order = 2)] public bool Enabled;
        [DataMember(Order = 3)] public float Amber;
        [DataMember(Order = 4)] public float Red;
    }

    [DataContract]
    internal sealed class GameRule
    {
        [DataMember(Order = 1)] public string Exe;        // e.g. "valorant-win64-shipping.exe"
        [DataMember(Order = 2)] public bool Hide;         // never show the overlay in this game
        [DataMember(Order = 3)] public string Preset = ""; // "" = use the active preset
        [DataMember(Order = 4)] public bool Summary;      // show the performance summary when this game closes
        [DataMember(Name = "Layout", Order = 5)] public string Layout = ""; // 2.0: "" = follow the preset | Compact | Full

        [OnDeserializing]
        void OnDeserializing(StreamingContext c) { Layout = ""; }
    }

    /// <summary>2.0 per-game overlay layout: Compact = one small row of frame stats, Full = the whole preset stacked.</summary>
    internal static class GameLayouts
    {
        public const string Preset = "", Compact = "Compact", Full = "Full";

        public static string Normalize(string v)
        {
            if (string.Equals(v, Compact, StringComparison.OrdinalIgnoreCase)) return Compact;
            if (string.Equals(v, Full, StringComparison.OrdinalIgnoreCase)) return Full;
            return Preset;
        }

        public static bool IsCompact(GameRule r) { return r != null && Normalize(r.Layout) == Compact; }
        public static bool IsFull(GameRule r) { return r != null && Normalize(r.Layout) == Full; }

        /// <summary>Compact keeps only frame stats (FPS, lows, frametime, latency). Everything else shows as the preset says.</summary>
        public static bool Shows(Stat id, string layout)
        {
            if (Normalize(layout) != Compact) return true;
            return id == Stat.Fps || id == Stat.Low1 || id == Stat.Low01 || id == Stat.FrameTime ||
                   id == Stat.Latency || id == Stat.ClickLatency || id == Stat.RealFps;
        }

        /// <summary>Compact is always one row, Full always stacked, otherwise the preset decides.</summary>
        public static bool Vertical(string layout, bool presetVertical)
        {
            string l = Normalize(layout);
            return l == Compact ? false : l == Full ? true : presetVertical;
        }
    }

    [DataContract]
    internal sealed class SensorPick
    {
        [DataMember(Order = 1)] public string Identifier = ""; // LibreHardwareMonitor sensor identifier, "" = automatic
        [DataMember(Order = 2)] public string Hardware = "";   // fallback match by names
        [DataMember(Order = 3)] public string Name = "";
        public bool IsAuto { get { return string.IsNullOrEmpty(Identifier); } }
    }

    /// <summary>Metric order helpers (the order lives in each preset's Items list in settings.json).</summary>
    internal static class MetricOrder
    {
        /// <summary>Back to the default order (<see cref="Stats.DisplayOrder"/>), keeping what's on or off.</summary>
        public static void ResetOrder(List<StatItem> items)
        {
            if (items == null) return;
            items.Sort((a, b) => Index(a).CompareTo(Index(b)));
        }

        /// <summary>Moves one metric up (-1) or down (+1). Returns the new index, or -1 when it can't move.</summary>
        public static int Move(List<StatItem> items, int index, int delta)
        {
            int to = index + delta;
            if (items == null || index < 0 || index >= items.Count || to < 0 || to >= items.Count || delta == 0) return -1;
            var it = items[index];
            items.RemoveAt(index);
            items.Insert(to, it);
            return to;
        }

        static int Index(StatItem it)
        {
            Stat s;
            return it != null && Stats.TryParse(it.Id, out s) ? Stats.DisplayRank(s) : int.MaxValue;
        }
    }

    [DataContract]
    internal sealed class FizzSettings
    {
        [DataMember(Order = 1)] public int Version = 1;
        [DataMember(Order = 2)] public string Mode = "Auto";          // Auto (games only) | Always
        [DataMember(Order = 3)] public string Corner = "TopLeft";     // TopLeft | TopRight | BottomLeft | BottomRight
        [DataMember(Order = 4)] public int Margin = 12;               // px at 100% scaling
        [DataMember(Order = 5)] public string ActivePreset = "Full";
        [DataMember(Order = 6)] public List<Preset> Presets = new List<Preset>();
        [DataMember(Order = 7)] public List<ThresholdSetting> Thresholds = new List<ThresholdSetting>();
        [DataMember(Order = 8)] public List<GameRule> Games = new List<GameRule>();
        [DataMember(Order = 9)] public List<string> NotGames = new List<string>();
        [DataMember(Order = 10)] public SensorPick CpuTempSensor = new SensorPick();
        [DataMember(Order = 11)] public SensorPick GpuTempSensor = new SensorPick();
        [DataMember(Order = 12)] public bool StartWithWindows = true;
        [DataMember(Order = 13)] public int SampleMs = 500;
        [DataMember(Order = 14)] public string HotkeyToggle = "Ctrl+Alt+F";
        [DataMember(Order = 15)] public string HotkeyLayout = "Ctrl+Alt+L";
        [DataMember(Order = 16)] public string HotkeyPreset = "Ctrl+Alt+P";
        [DataMember(Order = 17)] public bool FirstRunDone;
        [DataMember(Order = 18)] public bool SessionSummary = true;
        [DataMember(Order = 19)] public bool CsvLog;
        [DataMember(Order = 20)] public string Screen = "Active";     // Active (screen of the window in front) | Main (always the main screen)
        [DataMember(Order = 21)] public bool PinInWindow = true;      // windowed games: true = inside the game window, false = screen corner
        [DataMember(Name = "Theme", Order = 22)] public string UiTheme = "OLED"; // settings window + tray menu: OLED (2.0 default) | Dark | Light (the overlay keeps its own look)

        // ---- Fizz 2.0 (every new automation / extra feature starts OFF; look-and-feel keys keep the 1.3.0 look) ----
        [DataMember(Name = "smoothui", Order = 23)] public bool SmoothUi = true;            // animations in the settings window (also follows Windows' own animation setting)
        [DataMember(Name = "SidebarCollapsed", Order = 24)] public bool SidebarCollapsed;   // settings window side menu shows icons only
        [DataMember(Name = "AppAccent", Order = 25)] public string AppAccent = "#FF5C9E";  // settings window + tray accent (Fizz Pink)
        [DataMember(Name = "OffsetX", Order = 26)] public int OffsetX;                      // drag-to-place: nudge from the corner (96-dpi px)
        [DataMember(Name = "OffsetY", Order = 27)] public int OffsetY;
        [DataMember(Name = "frosted", Order = 28)] public bool Frosted;                     // frosted pill backdrop behind the stats
        [DataMember(Name = "frametimegraph", Order = 29)] public bool FrametimeGraph;       // small live frametime graph under the stats
        [DataMember(Name = "tempwarnings", Order = 30)] public bool TempWarnings;           // CPU 85/95 °C, GPU 80/90 °C turn amber/red
        [DataMember(Name = "ignoreapps", Order = 31)] public List<string> IgnoreApps = new List<string>(); // never show the overlay while these are in front
        [DataMember(Name = "sessiontracking", Order = 32)] public bool SessionTracking = true; // save a session summary per game (Sessions page), on by default from 2.0.2
        [DataMember(Name = "autoupdatecheck", Order = 33)] public bool AutoUpdateCheck;     // look for a new version on GitHub once a day
        [DataMember(Name = "uizoom", Order = 34)] public int UiZoom = 100;                  // Settings window zoom, 80..150 %
        // Settings window placement: X/Y in screen pixels, W/H in 96-dpi units (0 = never saved: default size, centred)
        [DataMember(Name = "WindowX", Order = 35)] public int WindowX;
        [DataMember(Name = "WindowY", Order = 36)] public int WindowY;
        [DataMember(Name = "WindowW", Order = 37)] public int WindowW;
        [DataMember(Name = "WindowH", Order = 38)] public int WindowH;
        [DataMember(Name = "WindowMaximized", Order = 39)] public bool WindowMaximized;
        /// <summary>2.0.2 turned session tracking on for everyone once; after that, the user's own choice stays.</summary>
        [DataMember(Name = "trackingdefault", Order = 40)] public bool TrackingDefaultApplied;
        [DataMember(Name = "showincapture", Order = 42)] public bool ShowInCapture = true; // let screen shares and recordings see the overlay (off: hidden from them). On by default (2.0.4)
        [DataMember(Name = "capturedefault", Order = 43)] public bool CaptureDefaultApplied; // 2.0.4 re-release turned ShowInCapture on once
        [DataMember(Order = 44)] public string HotkeyBenchmark = "Ctrl+Alt+B"; // start / stop a benchmark run
        [DataMember(Name = "minimaldefault", Order = 41)] public bool MinimalDefaultApplied; // 2.0.3: the new Minimal look was offered once

        [OnDeserializing]
        void OnDeserializing(StreamingContext c) { ApplyFieldDefaults(); }

        void ApplyFieldDefaults()
        {
            // DataContractSerializer skips constructors; reset field initializers for members missing from older files.
            Version = 1; Mode = "Auto"; Corner = "TopLeft"; Margin = 12; ActivePreset = "Full";
            UiTheme = "OLED";
            SmoothUi = true; SidebarCollapsed = false; AppAccent = "#FF5C9E"; OffsetX = OffsetY = 0; Frosted = false;
            FrametimeGraph = false; TempWarnings = false; IgnoreApps = new List<string>(); SessionTracking = true; AutoUpdateCheck = false;
            TrackingDefaultApplied = false;
            MinimalDefaultApplied = false;
            ShowInCapture = true;
            CaptureDefaultApplied = false;
            UiZoom = 100; WindowX = WindowY = WindowW = WindowH = 0; WindowMaximized = false;
            Presets = new List<Preset>(); Thresholds = new List<ThresholdSetting>(); Games = new List<GameRule>();
            NotGames = new List<string>(); CpuTempSensor = new SensorPick(); GpuTempSensor = new SensorPick();
            StartWithWindows = true; SampleMs = 500; HotkeyToggle = "Ctrl+Alt+F"; HotkeyLayout = "Ctrl+Alt+L"; HotkeyPreset = "Ctrl+Alt+P";
            HotkeyBenchmark = null; // Repair picks the default, unless another action already uses it
            SessionSummary = true; Screen = "Active"; PinInWindow = true;
        }

        // ---------- helpers ----------

        public bool AlwaysShow { get { return string.Equals(Mode, "Always", StringComparison.OrdinalIgnoreCase); } }
        public bool MainScreenOnly { get { return string.Equals(Screen, "Main", StringComparison.OrdinalIgnoreCase); } }

        public Preset FindPreset(string name)
        {
            if (!string.IsNullOrEmpty(name))
                foreach (var p in Presets) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        public Preset Active { get { return FindPreset(ActivePreset) ?? Presets[0]; } }

        public GameRule FindGame(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return null;
            foreach (var g in Games) if (string.Equals(g.Exe, exe, StringComparison.OrdinalIgnoreCase)) return g;
            return null;
        }

        public GameRule GetOrAddGame(string exe)
        {
            var g = FindGame(exe);
            if (g == null) { g = new GameRule { Exe = exe }; Games.Add(g); }
            return g;
        }

        public bool IsNotGame(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return false;
            foreach (var n in NotGames) if (string.Equals(n, exe, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>On the Ignore list: the overlay never shows while this app is in front, even over a game behind it.</summary>
        public bool IsIgnored(string exe)
        {
            if (string.IsNullOrEmpty(exe) || IgnoreApps == null) return false;
            foreach (var n in IgnoreApps) if (string.Equals(n, exe, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public ThresholdSetting Threshold(Stat id)
        {
            string key = Stats.Get(id).Key;
            foreach (var t in Thresholds) if (t.Id == key) return t;
            return null;
        }

        // ---------- defaults & repair ----------

        static readonly string[] DefaultNotGames =
        {
            "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "opera_gx.exe", "vivaldi.exe", "arc.exe", "zen.exe",
            "vlc.exe", "mpc-hc64.exe", "mpc-be64.exe", "potplayermini64.exe", "mpv.exe", "Video.UI.exe", "Microsoft.Media.Player.exe",
            "Spotify.exe", "Discord.exe", "Teams.exe", "ms-teams.exe", "Zoom.exe", "POWERPNT.EXE", "obs64.exe",
            "explorer.exe", "ApplicationFrameHost.exe", "SearchHost.exe", "StartMenuExperienceHost.exe", "ShellExperienceHost.exe",
            "LockApp.exe", "Code.exe", "devenv.exe", "WindowsTerminal.exe", "Claude.exe"
        };

        // Added in settings v2 (windowed-game detection): launchers, chat apps, capture tools, office apps.
        static readonly string[] NotGamesV2 =
        {
            "SnippingTool.exe", "ScreenClippingHost.exe", "ScreenSketch.exe", "PowerToys.exe", "PowerToys.ScreenRuler.exe",
            "steam.exe", "steamwebhelper.exe", "EpicGamesLauncher.exe", "EpicWebHelper.exe", "Battle.net.exe", "RiotClientUx.exe",
            "RiotClientServices.exe", "EADesktop.exe", "upc.exe", "GalaxyClient.exe", "XboxPcApp.exe", "msedgewebview2.exe",
            "WhatsApp.exe", "Telegram.exe", "Notion.exe", "Figma.exe", "notepad.exe", "WINWORD.EXE", "EXCEL.EXE", "ONENOTE.EXE",
            "OUTLOOK.EXE", "olk.exe", "Taskmgr.exe", "SystemSettings.exe", "mmc.exe", "Juice.exe", "Pour.exe", "Fizz.exe",
            "LibreHardwareMonitor.exe", "MSI Center.exe", "MSI.CentralServer.exe", "Photos.exe", "obs32.exe", "ShareX.exe"
        };

        public static FizzSettings CreateDefault()
        {
            var s = new FizzSettings();
            s.Repair();
            return s;
        }

        static Preset MakePreset(string name, params Stat[] on)
        {
            var p = new Preset { Name = name };
            var onSet = new HashSet<Stat>(on);
            foreach (var st in on) p.Items.Add(NewItem(st, true));
            foreach (var id in Stats.DisplayOrder) if (!onSet.Contains(id)) p.Items.Add(NewItem(id, false));
            return p;
        }

        /// <summary>
        /// Minimal (2.0.3): FPS, GPU and CPU temperature and load, VRAM and RAM in one small stacked card with quiet
        /// light grey labels and a soft grey outline.
        /// </summary>
        internal static Preset MakeMinimal()
        {
            var p = MakePreset("Minimal", Stat.Fps, Stat.GpuTemp, Stat.GpuLoad, Stat.CpuTemp, Stat.CpuLoad, Stat.Vram, Stat.Ram);
            p.Accent = MinimalAccent;
            p.FontSize = 15f;
            p.Opacity = 96;
            return p;
        }

        internal const string MinimalAccent = "#C8C8C8";

        /// <summary>The 1.x/2.0 Minimal default: only FPS on, default look. Anything the user changed is left alone.</summary>
        internal static bool IsOldMinimal(Preset p)
        {
            if (p == null || p.Items == null) return false;
            int on = 0; bool fps = false;
            foreach (var i in p.Items) if (i != null && i.On) { on++; if (string.Equals(i.Id, Stats.Get(Stat.Fps).Key, StringComparison.OrdinalIgnoreCase)) fps = true; }
            return on == 1 && fps && p.Vertical && p.Background && string.Equals(p.Accent, "#FF5C9E", StringComparison.OrdinalIgnoreCase)
                   && Math.Abs(p.FontSize - 10.5f) < 0.01f && p.Opacity == 95;
        }

        static StatItem NewItem(Stat id, bool on)
        {
            var d = Stats.Get(id);
            return new StatItem { Id = d.Key, On = on, Label = true, Unit = d.DefaultUnit };
        }

        /// <summary>True when any preset has this metric switched on.</summary>
        public bool AnyPresetShows(Stat id)
        {
            string key = Stats.Get(id).Key;
            foreach (var p in Presets)
                foreach (var i in p.Items)
                    if (i.On && string.Equals(i.Id, key, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Makes any loaded settings safe to use: fills gaps, drops junk, clamps ranges.</summary>
        public void Repair()
        {
            if (!CaptureDefaultApplied) { ShowInCapture = true; CaptureDefaultApplied = true; } // once: on by default (2.0.4 re-release)
            if (!TrackingDefaultApplied) { SessionTracking = true; TrackingDefaultApplied = true; } // once: on by default from 2.0.2
            if (Presets == null) Presets = new List<Preset>();
            if (Thresholds == null) Thresholds = new List<ThresholdSetting>();
            if (Games == null) Games = new List<GameRule>();
            UiTheme = Theme.ModeName(Theme.ParseMode(UiTheme)); // missing or unknown: OLED
            System.Drawing.Color appAccent;
            AppAccent = TryColor(AppAccent, out appAccent) ? Theme.Hex(appAccent) : "#FF5C9E";
            if (NotGames == null) NotGames = new List<string>();
            if (IgnoreApps == null) IgnoreApps = new List<string>();
            IgnoreApps.RemoveAll(string.IsNullOrWhiteSpace);
            if (CpuTempSensor == null) CpuTempSensor = new SensorPick();
            if (GpuTempSensor == null) GpuTempSensor = new SensorPick();
            Presets.RemoveAll(p => p == null || string.IsNullOrWhiteSpace(p.Name));
            Games.RemoveAll(g => g == null || string.IsNullOrWhiteSpace(g.Exe));
            foreach (var g in Games) g.Layout = GameLayouts.Normalize(g.Layout);
            NotGames.RemoveAll(string.IsNullOrWhiteSpace);

            if (Presets.Count == 0)
            {
                Presets.Add(MakePreset("Full", Stat.Fps, Stat.Low1, Stat.FrameTime, Stat.GpuTemp, Stat.GpuLoad, Stat.Vram,
                    Stat.CpuTemp, Stat.CpuLoad, Stat.Ram));
                Presets.Add(MakeMinimal());
                Presets.Add(MakePreset("Temps", Stat.Fps, Stat.GpuTemp, Stat.CpuTemp));
            }
            if (!MinimalDefaultApplied)
            {
                // once (2.0.3): a Minimal preset still on the old FPS-only default gets the new Minimal look
                int i = Presets.FindIndex(p => string.Equals(p.Name, "Minimal", StringComparison.OrdinalIgnoreCase));
                if (i >= 0 && IsOldMinimal(Presets[i])) Presets[i] = MakeMinimal();
                MinimalDefaultApplied = true;
            }
            if (!FirstRunDone && NotGames.Count == 0) NotGames.AddRange(DefaultNotGames);
            if (Version < 2)
            {
                foreach (var n in NotGamesV2) if (!IsNotGame(n)) NotGames.Add(n);
                Version = 2;
            }

            foreach (var p in Presets)
            {
                if (p.Items == null) p.Items = new List<StatItem>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                p.Items.RemoveAll(i => { Stat x; return i == null || !Stats.TryParse(i.Id, out x) || !seen.Add(i.Id); });
                AddMissing(p.Items, seen);
                if (p.FontSize < 7 || p.FontSize > 28 || float.IsNaN(p.FontSize)) p.FontSize = 10.5f;
                p.Opacity = Math.Max(20, Math.Min(100, p.Opacity));
                if (p.Layout != "Horizontal") p.Layout = "Vertical";
                System.Drawing.Color c;
                if (!TryColor(p.Accent, out c)) p.Accent = "#FF5C9E";
            }
            if (FindPreset(ActivePreset) == null) ActivePreset = Presets[0].Name;

            foreach (var d in Stats.All)
            {
                if (!d.HasThreshold && d.Id != Stat.PresentMode) continue;
                if (Threshold(d.Id) == null)
                    Thresholds.Add(new ThresholdSetting { Id = d.Key, Enabled = d.DefaultColors || d.Id == Stat.PresentMode, Amber = d.DefaultAmber, Red = d.DefaultRed });
            }

            if (Mode != "Always") Mode = "Auto";
            if (Screen != "Main") Screen = "Active";
            if (Corner != "TopRight" && Corner != "BottomLeft" && Corner != "BottomRight") Corner = "TopLeft";
            Margin = Math.Max(0, Math.Min(200, Margin));
            UiZoom = Theme.ClampZoom(UiZoom == 0 ? 100 : UiZoom);
            if (WindowW < 0 || WindowH < 0 || WindowW > 20000 || WindowH > 20000) WindowW = WindowH = 0;
            OffsetX = Math.Max(-8000, Math.Min(8000, OffsetX));
            OffsetY = Math.Max(-8000, Math.Min(8000, OffsetY));
            SampleMs = SampleMs <= 290 ? 250 : SampleMs <= 415 ? 333 : SampleMs <= 750 ? 500 : 1000; // 4x, 3x, 2x, 1x per second
            if (string.IsNullOrWhiteSpace(HotkeyToggle)) HotkeyToggle = "Ctrl+Alt+F";
            if (string.IsNullOrWhiteSpace(HotkeyLayout)) HotkeyLayout = "Ctrl+Alt+L";
            if (string.IsNullOrWhiteSpace(HotkeyPreset)) HotkeyPreset = "Ctrl+Alt+P";
            if (string.IsNullOrWhiteSpace(HotkeyBenchmark))
            {
                bool taken = false;
                foreach (var other in new[] { HotkeyToggle, HotkeyLayout, HotkeyPreset })
                    taken |= string.Equals(other, "Ctrl+Alt+B", StringComparison.OrdinalIgnoreCase);
                HotkeyBenchmark = taken ? "None" : "Ctrl+Alt+B";
            }
        }

        /// <summary>
        /// Adds metrics a preset doesn't have yet (switched off) at the end, keeping your saved order.
        /// The 2.0 metric 0.1% low is the exception: it lands right under 1% low.
        /// </summary>
        static void AddMissing(List<StatItem> items, HashSet<string> seen)
        {
            foreach (var id in Stats.DisplayOrder)
            {
                string key = Stats.Get(id).Key;
                if (seen.Contains(key)) continue;
                int at = items.Count;
                // Real FPS likewise lands right under FPS.
                if (id == Stat.Low01 || id == Stat.RealFps)
                {
                    string under = id == Stat.Low01 ? "low1" : "fps";
                    int pi = items.FindIndex(i => string.Equals(i.Id, under, StringComparison.OrdinalIgnoreCase));
                    if (pi >= 0) at = pi + 1;
                }
                items.Insert(at, NewItem(id, false));
                seen.Add(key);
            }
        }

        public static bool TryColor(string hex, out System.Drawing.Color c)
        {
            c = System.Drawing.Color.Empty;
            if (string.IsNullOrEmpty(hex)) return false;
            string h = hex.Trim().TrimStart('#');
            int v;
            if (h.Length != 6 || !int.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out v)) return false;
            c = System.Drawing.Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255);
            return true;
        }

        // ---------- persistence ----------

        public static string FilePath { get { return Path.Combine(Log.Dir, "settings.json"); } }

        /// <summary>
        /// True when settings.json exists but couldn't be read (locked by another program, or garbled and the backup copy
        /// failed). Then Fizz runs on defaults but never saves over that file, so nothing you set is lost.
        /// </summary>
        [IgnoreDataMember] public bool SaveBlocked;

        public static FizzSettings Load() { return Load(FilePath); }

        /// <summary>Reads settings, retrying briefly while another program has the file locked. Never throws.</summary>
        public static FizzSettings Load(string path)
        {
            if (!File.Exists(path)) return CreateDefault();
            string json = null;
            for (int attempt = 0; attempt < 6 && json == null; attempt++)
            {
                try { json = File.ReadAllText(path, Encoding.UTF8); }
                catch (FileNotFoundException) { return CreateDefault(); }
                catch (DirectoryNotFoundException) { return CreateDefault(); }
                catch (Exception ex)
                {
                    if (attempt == 5)
                    {
                        Log.Error("Settings.Load (locked)", ex);
                        var locked = CreateDefault();
                        locked.SaveBlocked = true; // don't overwrite a file we couldn't read
                        return locked;
                    }
                    System.Threading.Thread.Sleep(60);
                }
            }
            try
            {
                var s = FromJson(json);
                if (s != null) return s;
                throw new InvalidDataException("empty settings");
            }
            catch (Exception ex)
            {
                Log.Error("Settings.Load", ex);
                var fresh = CreateDefault();
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    File.Copy(path, Path.Combine(dir, "settings.broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"), true);
                }
                catch (Exception copyEx)
                {
                    Log.Error("Settings.Backup", copyEx);
                    fresh.SaveBlocked = true; // no copy of the old file: keep it untouched
                }
                return fresh;
            }
        }

        public void Save() { Save(FilePath); }

        /// <summary>
        /// Atomic save: write settings.json.tmp, then swap it in (retrying briefly if the file is locked).
        /// A crash or power cut mid-save can't leave a half-written settings file. Returns false if it couldn't save.
        /// </summary>
        public bool Save(string path)
        {
            if (SaveBlocked) { Log.Throttled("settings-blocked", "Settings not saved: settings.json couldn't be read at startup, so it's left as it was", 600); return false; }
            string tmp = path + ".tmp";
            try
            {
                File.WriteAllText(tmp, ToJson(), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Error("Settings.Save", ex); TryDelete(tmp); return false; }
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (File.Exists(path)) File.Replace(tmp, path, null, true);
                    else File.Move(tmp, path);
                    return true;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    if (attempt >= 5) { Log.Error("Settings.Save", ex); TryDelete(tmp); return false; }
                    System.Threading.Thread.Sleep(50 + attempt * 30);
                }
                catch (Exception ex) { Log.Error("Settings.Save", ex); TryDelete(tmp); return false; }
            }
        }

        static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch { } }

        public string ToJson()
        {
            using (var ms = new MemoryStream())
            {
                using (var w = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, false, true, "  "))
                {
                    new DataContractJsonSerializer(typeof(FizzSettings)).WriteObject(w, this);
                    w.Flush();
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public static FizzSettings FromJson(string json)
        {
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var s = (FizzSettings)new DataContractJsonSerializer(typeof(FizzSettings)).ReadObject(ms);
                s.Repair();
                return s;
            }
        }
    }

    /// <summary>
    /// Where the Settings window opens: the saved spot when it's still on a screen, otherwise centred on the main screen.
    /// Pure maths (screens are passed in), so it is tested without a real desktop.
    /// </summary>
    internal static class WindowPlacement
    {
        public const int DefaultW = 940, DefaultH = 680, MinW = 760, MinH = 540;

        /// <param name="saved">Saved bounds in pixels (Width 0 = nothing saved).</param>
        /// <param name="workAreas">Screen work areas, main screen first.</param>
        public static Rectangle Restore(Rectangle saved, Rectangle[] workAreas, Size defaultSize, Size minSize)
        {
            if (workAreas == null || workAreas.Length == 0) workAreas = new[] { new Rectangle(0, 0, 1920, 1040) };
            Rectangle main = workAreas[0];
            if (saved.Width <= 0 || saved.Height <= 0)
                return Fit(new Rectangle(main.X + (main.Width - defaultSize.Width) / 2, main.Y + (main.Height - defaultSize.Height) / 2, defaultSize.Width, defaultSize.Height), main, minSize);

            // the screen holding most of the window; if its title bar can't be grabbed anywhere, start over on the main screen
            Rectangle best = Rectangle.Empty; long bestArea = 0;
            foreach (var wa in workAreas)
            {
                var i = Rectangle.Intersect(wa, saved);
                long a = (long)i.Width * i.Height;
                if (a > bestArea) { bestArea = a; best = wa; }
            }
            var title = new Rectangle(saved.X + 40, saved.Y, Math.Max(1, saved.Width - 80), 32);
            bool grabbable = false;
            foreach (var wa in workAreas) { var i = Rectangle.Intersect(wa, title); if (i.Width >= 64 && i.Height >= 16) { grabbable = true; break; } }
            if (bestArea == 0 || !grabbable)
                return Fit(new Rectangle(main.X + (main.Width - saved.Width) / 2, main.Y + (main.Height - saved.Height) / 2, saved.Width, saved.Height), main, minSize);
            return Fit(saved, best, minSize);
        }

        /// <summary>At least <paramref name="min"/> (unless the screen is smaller), at most the work area, fully inside it.</summary>
        public static Rectangle Fit(Rectangle r, Rectangle work, Size min)
        {
            int w = Math.Min(work.Width, Math.Max(Math.Min(min.Width, work.Width), r.Width));
            int h = Math.Min(work.Height, Math.Max(Math.Min(min.Height, work.Height), r.Height));
            int x = Math.Max(work.X, Math.Min(work.Right - w, r.X));
            int y = Math.Max(work.Y, Math.Min(work.Bottom - h, r.Y));
            return new Rectangle(x, y, w, h);
        }
    }
}
