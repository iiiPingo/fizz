using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Fizz
{
    /// <summary>PC details that go into a diagnostic export. Non-sensitive only.</summary>
    internal sealed class DiagnosticInfo
    {
        public string CpuName = "", GpuName = "", GpuDriver = "", OsBuild = "", PawnIoStatus = "", PresentMonStatus = "", FizzVersion = "";
        public float RamGb = float.NaN;
        public int MonitorHz;
        public List<KeyValuePair<string, string>> Settings = new List<KeyValuePair<string, string>>();
    }

    /// <summary>"Export diagnostic": a small zip (summary.txt + timeline.csv) with personal paths and the user name stripped.</summary>
    internal static class DiagnosticExport
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public static string Sanitize(string text, string userProfile, string userName)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            string s = text;
            if (!string.IsNullOrEmpty(userProfile) && userProfile.Trim().Length >= 3)
            {
                string prof = userProfile.Trim().TrimEnd('\\', '/');
                foreach (var form in new[] { prof, prof.Replace('\\', '/'), prof.Replace('/', '\\') })
                    s = Regex.Replace(s, Regex.Escape(form), "%USERPROFILE%", RegexOptions.IgnoreCase);
            }
            // any other user folder, e.g. D:\Users\someone\... or C:/Users/someone/...
            s = Regex.Replace(s, @"(?i)\b([A-Z]:[\\/]+Users[\\/]+)(?!<user>)[^\\/:*?""<>|\r\n]+", m => m.Groups[1].Value + "<user>");
            if (!string.IsNullOrEmpty(userName) && userName.Trim().Length >= 2)
                s = Regex.Replace(s, @"(?<![A-Za-z0-9_])" + Regex.Escape(userName.Trim()) + @"(?![A-Za-z0-9_])", "<user>", RegexOptions.IgnoreCase);
            return s;
        }

        public static string FileName(string game, DateTime local)
        {
            string g = (game ?? "").Trim();
            if (g.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) g = g.Substring(0, g.Length - 4);
            var sb = new StringBuilder();
            foreach (char c in g) sb.Append((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-' ? c : '_');
            string label = sb.ToString().Trim('_', '.');
            if (label.Length == 0) label = "Game";
            if (label.Length > 40) label = label.Substring(0, 40);
            return "Fizz-Diagnostic-" + label + "-" + local.ToString("yyyyMMdd-HHmm", Inv) + ".zip";
        }

        static string F(float v, string fmt = "0") { return float.IsNaN(v) || float.IsInfinity(v) ? "--" : v.ToString(fmt, Inv); }

        static string MmSs(int t) { return (t / 60).ToString("00", Inv) + ":" + (t % 60).ToString("00", Inv); }

        public static string BuildSummary(SessionRecord r, DiagnosticInfo info)
        {
            info = info ?? new DiagnosticInfo();
            var s = r != null && r.Summary != null ? r.Summary : new SessionSummaryStats();
            var sb = new StringBuilder();
            sb.AppendLine("Fizz diagnostic");
            sb.AppendLine("Made " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", Inv));
            sb.AppendLine();
            sb.AppendLine("System");
            sb.AppendLine("  CPU: " + Or(info.CpuName));
            sb.AppendLine("  GPU: " + Or(info.GpuName) + (string.IsNullOrEmpty(info.GpuDriver) ? "" : " (driver " + info.GpuDriver + ")"));
            sb.AppendLine("  RAM: " + (float.IsNaN(info.RamGb) ? "unknown" : F(info.RamGb, "0.0") + " GB"));
            sb.AppendLine("  Windows: " + Or(info.OsBuild));
            sb.AppendLine("  Monitor: " + (info.MonitorHz > 0 ? info.MonitorHz + " Hz" : "unknown"));
            sb.AppendLine();
            sb.AppendLine("Fizz");
            sb.AppendLine("  Version: " + Or(info.FizzVersion));
            sb.AppendLine("  PawnIO (CPU temps): " + Or(info.PawnIoStatus));
            sb.AppendLine("  PresentMon (FPS): " + Or(info.PresentMonStatus));
            if (info.Settings != null && info.Settings.Count > 0)
            {
                sb.AppendLine("  Settings:");
                foreach (var kv in info.Settings) sb.AppendLine("    " + kv.Key + " = " + kv.Value);
            }
            sb.AppendLine();
            if (r != null)
            {
                sb.AppendLine("Session");
                sb.AppendLine("  Game: " + Or(r.GameLabel));
                sb.AppendLine("  Started: " + r.StartedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", Inv));
                sb.AppendLine("  Length: " + (r.DurationS / 60) + " min " + (r.DurationS % 60) + " s" + (r.Finished ? "" : " (not finished)"));
                sb.AppendLine("  Frames: " + s.Frames);
                sb.AppendLine("  Avg FPS: " + F(s.AvgFps) + "   1% low: " + F(s.Low1) + "   0.1% low: " + F(s.Low01));
                sb.AppendLine("  Smoothness: " + F(s.Smoothness, "0.0") + "%   Stutter spikes: " + s.Stutters);
                sb.AppendLine("  Frametime: avg " + F(s.AvgFrameMs, "0.0") + " ms, peak " + F(s.PeakFrameMs, "0.0") + " ms");
                sb.AppendLine("  Max temps: CPU " + F(s.MaxCpuTemp) + " C, GPU " + F(s.MaxGpuTemp) + " C");
                sb.AppendLine("  Load: CPU avg " + F(s.AvgCpuLoad) + "% peak " + F(s.PeakCpuLoad) + "%, GPU avg " + F(s.AvgGpuLoad) + "% peak " + F(s.PeakGpuLoad) + "%");
                sb.AppendLine("  Peak VRAM: " + F(s.PeakVramMb) + " MB" + (float.IsNaN(s.VramTotalMb) ? "" : " of " + F(s.VramTotalMb) + " MB") + "   Peak RAM: " + F(s.PeakRamMb) + " MB");
                sb.AppendLine("  Power: avg " + F(s.AvgPowerW) + " W, peak " + F(s.PeakPowerW) + " W");
                sb.AppendLine();
                sb.AppendLine("Worst stutters (time into the session)");
                if (r.WorstStutterSeconds == null || r.WorstStutterSeconds.Count == 0) sb.AppendLine("  none");
                else
                {
                    var byT = new Dictionary<int, SessionPoint>();
                    if (r.Points != null) foreach (var p in r.Points) byT[p.T] = p;
                    int i = 0;
                    foreach (int t in r.WorstStutterSeconds)
                    {
                        if (++i > 10) break;
                        SessionPoint p;
                        sb.AppendLine("  " + MmSs(t) + (byT.TryGetValue(t, out p) ? "  " + F(p.MaxFrameMs, "0.0") + " ms" : ""));
                    }
                }
                sb.AppendLine();
            }
            sb.AppendLine("Performance notes");
            foreach (var n in SessionStore.PerformanceNotes(r)) sb.AppendLine("  " + n);
            return sb.ToString();
        }

        static string Or(string s) { return string.IsNullOrWhiteSpace(s) ? "unknown" : s; }

        static string C(float v, string fmt) { return float.IsNaN(v) || float.IsInfinity(v) ? "" : v.ToString(fmt, Inv); }

        public static string BuildTimelineCsv(SessionRecord r)
        {
            var sb = new StringBuilder();
            sb.Append("t_s,fps,frametime_ms,max_frametime_ms,cpu_temp_c,gpu_temp_c,cpu_load_pct,gpu_load_pct,vram_mb,ram_mb,power_w\n");
            if (r != null && r.Points != null)
                foreach (var p in r.Points)
                {
                    sb.Append(p.T.ToString(Inv)).Append(',').Append(C(p.Fps, "0.#")).Append(',').Append(C(p.FrameMs, "0.##")).Append(',')
                      .Append(C(p.MaxFrameMs, "0.##")).Append(',').Append(C(p.CpuTemp, "0.#")).Append(',').Append(C(p.GpuTemp, "0.#")).Append(',')
                      .Append(C(p.CpuLoad, "0.#")).Append(',').Append(C(p.GpuLoad, "0.#")).Append(',').Append(C(p.VramMb, "0")).Append(',')
                      .Append(C(p.RamMb, "0")).Append(',').Append(C(p.PowerW, "0.#")).Append('\n');
                }
            return sb.ToString();
        }

        public static string Export(SessionRecord r, DiagnosticInfo info, string outDir, string userProfile, string userName)
        {
            Directory.CreateDirectory(outDir);
            string name = FileName(r != null ? r.Game : "", DateTime.Now);
            string path = Path.Combine(outDir, name), tmp = path + ".tmp";
            string summary = Sanitize(BuildSummary(r, info), userProfile, userName);
            string csv = Sanitize(BuildTimelineCsv(r), userProfile, userName);
            try
            {
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    Entry(zip, "summary.txt", summary);
                    Entry(zip, "timeline.csv", csv);
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return path;
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        static void Entry(ZipArchive zip, string name, string text)
        {
            var e = zip.CreateEntry(name, CompressionLevel.Optimal);
            using (var s = e.Open())
            {
                var b = Utf8.GetBytes(text);
                s.Write(b, 0, b.Length);
            }
        }

        // ---------- collecting PC details (best effort, read-only) ----------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        const int ENUM_CURRENT_SETTINGS = -1;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);

        public static DiagnosticInfo Collect(string cpuName, string gpuName, bool pawnReady, string pawnText, string pmText,
            IEnumerable<KeyValuePair<string, string>> settings)
        {
            var d = new DiagnosticInfo
            {
                CpuName = cpuName ?? "", GpuName = gpuName ?? "",
                PawnIoStatus = string.IsNullOrEmpty(pawnText) ? (pawnReady ? "Ready" : "Not installed") : pawnText,
                PresentMonStatus = pmText ?? ""
            };
            try { if (settings != null) d.Settings.AddRange(settings); } catch { }
            try { d.FizzVersion = typeof(DiagnosticExport).Assembly.GetName().Version.ToString(3); } catch { }
            try
            {
                var m = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX)) };
                if (Native.GlobalMemoryStatusEx(ref m)) d.RamGb = (float)(m.ullTotalPhys / (1024.0 * 1024 * 1024));
            }
            catch { }
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    if (k != null)
                    {
                        string product = Convert.ToString(k.GetValue("ProductName"));
                        string build = Convert.ToString(k.GetValue("CurrentBuild"));
                        object ubr = k.GetValue("UBR");
                        int b;
                        // Windows 11 still says "Windows 10" in ProductName
                        if (int.TryParse(build, out b) && b >= 22000 && product != null) product = product.Replace("Windows 10", "Windows 11");
                        d.OsBuild = (product + " build " + build + (ubr != null ? "." + ubr : "")).Trim();
                    }
            }
            catch { }
            if (string.IsNullOrEmpty(d.OsBuild)) d.OsBuild = Environment.OSVersion.VersionString;
            try
            {
                const string cls = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
                string first = null;
                for (int i = 0; i < 10; i++)
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(cls + "\\" + i.ToString("0000", Inv)))
                    {
                        if (k == null) continue;
                        string ver = Convert.ToString(k.GetValue("DriverVersion"));
                        string desc = Convert.ToString(k.GetValue("DriverDesc"));
                        if (string.IsNullOrEmpty(ver)) continue;
                        if (first == null) first = ver;
                        if (!string.IsNullOrEmpty(gpuName) && !string.IsNullOrEmpty(desc) &&
                            (gpuName.IndexOf(desc, StringComparison.OrdinalIgnoreCase) >= 0 || desc.IndexOf(gpuName, StringComparison.OrdinalIgnoreCase) >= 0))
                        { d.GpuDriver = ver; break; }
                    }
                }
                if (string.IsNullOrEmpty(d.GpuDriver) && first != null) d.GpuDriver = first;
            }
            catch { }
            try
            {
                var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmDisplayFrequency > 1) d.MonitorHz = dm.dmDisplayFrequency;
            }
            catch { }
            return d;
        }
    }
}
