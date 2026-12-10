using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace Fizz
{
    internal sealed class ReleaseInfo
    {
        public string Tag, Name, Body, HtmlUrl, ZipUrl, ZipName;
        public long ZipSize;
    }

    /// <summary>
    /// Built-in updater. Talks to GitHub only when the user clicks "Check for updates" (or turned on the startup check).
    /// Updates the files next to Fizz.exe, keeps a backup and rolls back if anything fails. Never touches %APPDATA%\Fizz.
    /// </summary>
    internal static class Updater
    {
        public const string LatestUrl = "https://api.github.com/repos/iiiPingo/Fizz/releases/latest";
        public const string OfflineError = "Couldn't reach GitHub. Check your connection and try again.";
        const string StagingName = "update.staging", BackupName = "update.backup";

        public static Version Current
        {
            get
            {
                try { var v = typeof(Updater).Assembly.GetName().Version; return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }
                catch { return new Version(0, 0, 0); }
            }
        }

        static readonly Regex VersionRx = new Regex(@"(?<![0-9.])(\d+)\.(\d+)(?:\.(\d+))?(?:\.(\d+))?", RegexOptions.CultureInvariant);

        public static bool TryParseVersion(string s, out Version v)
        {
            v = null;
            if (string.IsNullOrWhiteSpace(s)) return false;
            var m = VersionRx.Match(s);
            if (!m.Success) return false;
            try
            {
                int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
                int c = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
                v = new Version(a, b, c);
                return true;
            }
            catch { return false; }
        }

        public static bool IsNewer(string latestTag, Version current)
        {
            Version latest;
            if (!TryParseVersion(latestTag, out latest) || current == null) return false;
            var cur = new Version(current.Major, current.Minor, Math.Max(0, current.Build));
            return latest > cur;
        }

        [DataContract] sealed class GhAsset
        {
            [DataMember(Name = "name")] public string Name;
            [DataMember(Name = "browser_download_url")] public string Url;
            [DataMember(Name = "size")] public long Size;
        }

        [DataContract] sealed class GhRelease
        {
            [DataMember(Name = "tag_name")] public string Tag;
            [DataMember(Name = "name")] public string Name;
            [DataMember(Name = "body")] public string Body;
            [DataMember(Name = "html_url")] public string HtmlUrl;
            [DataMember(Name = "assets")] public List<GhAsset> Assets;
        }

        public static ReleaseInfo ParseRelease(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                GhRelease g;
                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                    g = (GhRelease)new DataContractJsonSerializer(typeof(GhRelease)).ReadObject(ms);
                if (g == null || string.IsNullOrEmpty(g.Tag)) return null;
                var r = new ReleaseInfo { Tag = g.Tag, Name = g.Name ?? g.Tag, Body = g.Body ?? "", HtmlUrl = g.HtmlUrl ?? "" };
                GhAsset pick = null;
                if (g.Assets != null)
                {
                    foreach (var a in g.Assets)
                        if (a != null && a.Name != null && a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && a.Name.IndexOf("Fizz", StringComparison.OrdinalIgnoreCase) >= 0) { pick = a; break; }
                    if (pick == null)
                        foreach (var a in g.Assets)
                            if (a != null && a.Name != null && a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { pick = a; break; }
                }
                if (pick != null) { r.ZipName = pick.Name; r.ZipUrl = pick.Url; r.ZipSize = pick.Size; }
                return r;
            }
            catch (Exception ex) { Log.Error("Updater.Parse", ex); return null; }
        }

        static HttpWebRequest Request(string url, int timeoutMs, string accept)
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Fizz-Updater/" + Current.ToString(3);
            req.Accept = accept;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return req;
        }

        public static ReleaseInfo FetchLatest(int timeoutMs, out string error)
        {
            error = null;
            if (timeoutMs <= 0) timeoutMs = 8000;
            try
            {
                var req = Request(LatestUrl, timeoutMs, "application/vnd.github+json");
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var rd = new StreamReader(s, Encoding.UTF8))
                {
                    var r = ParseRelease(rd.ReadToEnd());
                    if (r == null) error = "GitHub sent something Fizz couldn't read. Try again later.";
                    return r;
                }
            }
            catch (WebException ex)
            {
                var hr = ex.Response as HttpWebResponse;
                error = hr != null && hr.StatusCode == HttpStatusCode.NotFound ? "No releases found yet." : OfflineError;
                Log.Warn("Update check failed: " + ex.Message);
                return null;
            }
            catch (Exception ex) { error = OfflineError; Log.Error("Updater.Fetch", ex); return null; }
        }

        public static string Download(ReleaseInfo r, string tempDir, Action<int> progressPct, out string error)
        {
            error = null;
            if (r == null || string.IsNullOrEmpty(r.ZipUrl)) { error = "This release has no zip to download."; return null; }
            string path = null;
            try
            {
                Directory.CreateDirectory(tempDir);
                string name = string.IsNullOrEmpty(r.ZipName) ? "Fizz-update.zip" : Path.GetFileName(r.ZipName);
                path = Path.Combine(tempDir, name);
                string tmp = path + ".part";
                var req = Request(r.ZipUrl, 30000, "application/octet-stream");
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                {
                    long total = resp.ContentLength > 0 ? resp.ContentLength : r.ZipSize, got = 0;
                    var buf = new byte[81920];
                    int n, lastPct = -1;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        fs.Write(buf, 0, n);
                        got += n;
                        if (total > 0 && progressPct != null)
                        {
                            int pct = (int)Math.Min(100, got * 100 / total);
                            if (pct != lastPct) { lastPct = pct; try { progressPct(pct); } catch { } }
                        }
                    }
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return path;
            }
            catch (WebException ex) { error = OfflineError; Log.Warn("Update download failed: " + ex.Message); return null; }
            catch (Exception ex) { error = "Download failed: " + ex.Message; Log.Error("Updater.Download", ex); return null; }
        }

        static bool BadEntry(string full)
        {
            if (string.IsNullOrEmpty(full)) return true;
            string n = full.Replace('\\', '/');
            if (n.StartsWith("/") || n.Contains(":")) return true;
            foreach (var part in n.Split('/')) if (part == "..") return true;
            return false;
        }

        /// <summary>The folder inside the zip ("" or "Fizz/") that holds Fizz.exe, or null.</summary>
        static string ExeFolder(ZipArchive zip)
        {
            foreach (var e in zip.Entries)
            {
                string n = e.FullName.Replace('\\', '/');
                if (string.Equals(n, "Fizz.exe", StringComparison.OrdinalIgnoreCase)) return "";
            }
            foreach (var e in zip.Entries)
            {
                string n = e.FullName.Replace('\\', '/');
                int slash = n.IndexOf('/');
                if (slash > 0 && n.IndexOf('/', slash + 1) < 0 && string.Equals(n.Substring(slash + 1), "Fizz.exe", StringComparison.OrdinalIgnoreCase))
                    return n.Substring(0, slash + 1);
            }
            return null;
        }

        public static bool ValidateZip(string zipPath, out string error)
        {
            error = null;
            try
            {
                using (var zip = new ZipArchive(File.OpenRead(zipPath), ZipArchiveMode.Read))
                {
                    foreach (var e in zip.Entries)
                        if (BadEntry(e.FullName)) { error = "The update zip has an unsafe file path, so Fizz didn't use it."; return false; }
                    if (ExeFolder(zip) == null) { error = "The update zip doesn't contain Fizz.exe."; return false; }
                    return true;
                }
            }
            catch (Exception ex) { error = "The update zip is damaged: " + ex.Message; return false; }
        }

        static string Under(string root, string rel)
        {
            string full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
            string r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(r, StringComparison.OrdinalIgnoreCase)) throw new IOException("path escapes the install folder: " + rel);
            return full;
        }

        static void DeleteDir(string d) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { } }

        public static bool Apply(string zipPath, string installDir, out string newExePath, out string error)
        {
            newExePath = null; error = null;
            if (!ValidateZip(zipPath, out error)) return false;
            installDir = Path.GetFullPath(installDir);
            string staging = Path.Combine(installDir, StagingName), backup = Path.Combine(installDir, BackupName);
            var backedUp = new List<KeyValuePair<string, string>>(); // (destination, backup copy)
            var added = new List<string>();
            try
            {
                DeleteDir(staging); DeleteDir(backup);
                Directory.CreateDirectory(staging);
                Directory.CreateDirectory(backup);
                string folder;
                using (var zip = new ZipArchive(File.OpenRead(zipPath), ZipArchiveMode.Read))
                {
                    folder = ExeFolder(zip);
                    foreach (var e in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(e.Name)) continue; // folder entry
                        string target = Under(staging, e.FullName.Replace('\\', '/'));
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        using (var es = e.Open()) using (var fs = new FileStream(target, FileMode.Create, FileAccess.Write)) es.CopyTo(fs);
                    }
                }
                string src = folder.Length == 0 ? staging : Under(staging, folder.TrimEnd('/'));
                if (!File.Exists(Path.Combine(src, "Fizz.exe"))) { error = "The update zip doesn't contain Fizz.exe."; return Fail(staging, backedUp, added); }

                foreach (var file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
                {
                    string rel = file.Substring(src.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    string dest = Under(installDir, rel);
                    if (dest.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                        dest.StartsWith(backup + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    if (Directory.Exists(dest)) throw new IOException("a folder is in the way of " + rel);
                    if (File.Exists(dest))
                    {
                        string bak = Under(backup, rel + ".old");
                        Directory.CreateDirectory(Path.GetDirectoryName(bak));
                        File.Move(dest, bak); // a running exe can be renamed, not overwritten
                        backedUp.Add(new KeyValuePair<string, string>(dest, bak));
                    }
                    else added.Add(dest);
                    File.Copy(file, dest, false);
                }
                newExePath = Path.Combine(installDir, "Fizz.exe");
                DeleteDir(staging);
                Log.Info("Update applied: " + backedUp.Count + " files replaced, " + added.Count + " added");
                return true;
            }
            catch (Exception ex)
            {
                error = "Update failed, so Fizz put the old files back: " + ex.Message;
                Log.Error("Updater.Apply", ex);
                newExePath = null;
                return Fail(staging, backedUp, added);
            }
        }

        static bool Fail(string staging, List<KeyValuePair<string, string>> backedUp, List<string> added)
        {
            foreach (var a in added) { try { if (File.Exists(a)) File.Delete(a); } catch (Exception ex) { Log.Error("Updater.Rollback", ex); } }
            for (int i = backedUp.Count - 1; i >= 0; i--)
            {
                var kv = backedUp[i];
                try
                {
                    if (File.Exists(kv.Key)) File.Delete(kv.Key);
                    File.Move(kv.Value, kv.Key);
                }
                catch (Exception ex) { Log.Error("Updater.Rollback", ex); }
            }
            DeleteDir(staging);
            return false;
        }

        public static void CleanupOldBackups(string installDir)
        {
            if (string.IsNullOrEmpty(installDir)) return;
            DeleteDir(Path.Combine(installDir, BackupName));
            DeleteDir(Path.Combine(installDir, StagingName));
        }

        public static bool LaunchUpdated(string exePath)
        {
            try
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return false;
                var p = Process.Start(new ProcessStartInfo(exePath, "--replace") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exePath) });
                return p != null;
            }
            catch (Exception ex) { Log.Error("Updater.Launch", ex); return false; }
        }
    }
}
