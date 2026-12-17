using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Qub3.Launcher
{
    static class Program
    {
        public const string DefaultServer = "https://qub3.dev/";
        public const string LauncherVersion = "3.1.0";

        [STAThread]
        static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;

            bool checkOnly = false;
            bool discordLogin = false;
            string cliServer = null;
            string screenshotPath = null;
            int initialTab = 0;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--check-only") checkOnly = true;
                else if (args[i] == "--discord-login") discordLogin = true;
                else if (args[i] == "--server" && i + 1 < args.Length) cliServer = args[++i];
                else if (args[i] == "--screenshot" && i + 1 < args.Length) screenshotPath = args[++i];
                else if (args[i] == "--tab" && i + 1 < args.Length) int.TryParse(args[++i], out initialTab);
            }

            if (checkOnly)
            {
                try
                {
                    string srv = LauncherCore.NormalizeServer(cliServer ?? DefaultServer);
                    var task = LauncherCore.CheckRemoteAsync(srv, baseDir);
                    task.Wait(15000);
                    var r = task.Result;
                    Console.WriteLine(string.Format(
                        "{{\"ok\":{0},\"server\":\"{1}\",\"serverOnline\":{2},\"serverBuild\":\"{3}\",\"installedCommit\":\"{4}\",\"remoteCommit\":\"{5}\",\"remoteVersion\":\"{6}\",\"remoteFile\":\"{7}\",\"updateAvailable\":{8},\"gamePresent\":{9}}}",
                        r.ManifestOk ? "true" : "false",
                        EscapeJson(srv),
                        r.ServerOnline ? "true" : "false",
                        EscapeJson(r.ServerBuild ?? ""),
                        EscapeJson(r.InstalledCommit ?? ""),
                        EscapeJson(r.RemoteCommit ?? ""),
                        EscapeJson(r.RemoteVersion ?? ""),
                        EscapeJson(r.RemoteFile ?? ""),
                        r.UpdateAvailable ? "true" : "false",
                        r.GamePresent ? "true" : "false"
                    ));
                    return r.ServerOnline ? 0 : 2;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("CHECK_ERROR: " + ex.Message);
                    return 1;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm(baseDir, cliServer, screenshotPath, initialTab, discordLogin));
            return 0;
        }

        static string EscapeJson(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }
    }

    sealed class LocalVersionInfo
    {
        public string Version = "";
        public string Commit = "";
    }

    sealed class NewsEntry
    {
        public string Title = "";
        public string Body = "";
    }

    sealed class NewsGroup
    {
        public string DateLabel = "";
        public List<NewsEntry> Entries = new List<NewsEntry>();
    }

    sealed class CheckResult
    {
        public bool ServerOnline;
        public string ServerBuild;
        public string ServerCommit;
        public bool ManifestOk;
        public string ManifestError;
        public string RemoteVersion;
        public string RemoteCommit;
        public string RemoteFile;
        public string RemoteSha256;
        public long RemoteSize;
        public string RemoteNotes;
        public string RemoteLauncherFile;
        public string RemoteLauncherSha256;
        public string InstalledVersion;
        public string InstalledCommit;
        public bool GamePresent;
        public bool UpdateAvailable;
        public bool LauncherUpdateAvailable;
        public List<NewsGroup> News = new List<NewsGroup>();
    }

    static class LauncherCore
    {
        public static readonly HttpClient Http = CreateClient();

        static HttpClient CreateClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("QUB3-Launcher/" + Program.LauncherVersion);
            return c;
        }

        public static string NormalizeServer(string raw)
        {
            string s = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(s)) s = Program.DefaultServer;
            if (!s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                !s.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                s = "https://" + s;
            Uri uri;
            if (!Uri.TryCreate(s, UriKind.Absolute, out uri))
                throw new ArgumentException("Invalid server URL.");
            bool ok = uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback);
            if (!ok)
                throw new ArgumentException("Server must use https:// (plain http:// is allowed only on localhost).");
            return uri.GetLeftPart(UriPartial.Authority) + "/";
        }

        public static string VersionPath(string baseDir) { return Path.Combine(baseDir, "version.json"); }
        public static string GameDir(string baseDir) { return Path.Combine(baseDir, "game"); }
        public static string GameExe(string baseDir) { return Path.Combine(GameDir(baseDir), "QUB3-Native.exe"); }

        public static LocalVersionInfo LoadLocalVersion(string baseDir)
        {
            var v = new LocalVersionInfo();
            try
            {
                string path = VersionPath(baseDir);
                if (File.Exists(path))
                {
                    string text = File.ReadAllText(path, Encoding.UTF8);
                    v.Version = ReadJsonString(text, "version") ?? "";
                    v.Commit = ReadJsonString(text, "commit") ?? "";
                }
            }
            catch { }
            return v;
        }

        public static void SaveLocalVersion(string baseDir, string version, string commit)
        {
            string json = "{\n  \"version\": \"" + Escape(version ?? "") + "\",\n  \"commit\": \"" + Escape(commit ?? "") + "\"\n}\n";
            File.WriteAllText(VersionPath(baseDir), json, Encoding.UTF8);
        }

        static string Escape(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        static string ReadJsonString(string json, string key)
        {
            var m = Regex.Match(json ?? "", "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? UnescapeJson(m.Groups[1].Value) : null;
        }

        static string UnescapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Regex.Replace(s, @"\\([""\\/bfnrt]|u[0-9a-fA-F]{4})", m =>
            {
                string g = m.Groups[1].Value;
                switch (g[0])
                {
                    case '"': return "\"";
                    case '\\': return "\\";
                    case '/': return "/";
                    case 'b': return "\b";
                    case 'f': return "\f";
                    case 'n': return "\n";
                    case 'r': return "\r";
                    case 't': return "\t";
                    case 'u':
                        int code;
                        if (int.TryParse(g.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            return ((char)code).ToString();
                        return m.Value;
                    default: return g;
                }
            });
        }

        static string FormatDateLabel(string iso)
        {
            DateTime dt;
            if (DateTime.TryParseExact(iso ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                return dt.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture).ToUpperInvariant();
            return (iso ?? "").ToUpperInvariant();
        }

        static List<NewsGroup> ParseLauncherNewsJson(string json)
        {
            var groups = new List<NewsGroup>();
            if (string.IsNullOrEmpty(json)) return groups;
            var gm = Regex.Matches(json, "\"date\"\\s*:\\s*\"([^\"]+)\"\\s*,\\s*\"entries\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
            foreach (Match m in gm)
            {
                var g = new NewsGroup { DateLabel = FormatDateLabel(m.Groups[1].Value) };
                string entriesBlock = m.Groups[2].Value;
                var em = Regex.Matches(entriesBlock, "\"title\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"\\s*,\\s*\"body\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Singleline);
                foreach (Match e in em)
                {
                    g.Entries.Add(new NewsEntry
                    {
                        Title = UnescapeJson(e.Groups[1].Value),
                        Body = UnescapeJson(e.Groups[2].Value)
                    });
                }
                if (g.Entries.Count > 0) groups.Add(g);
            }
            return groups;
        }

        static Dictionary<string, string> ParseSimpleYml(string text)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(text)) return map;
            string currentKey = null;
            var block = new StringBuilder();
            foreach (string rawLine in text.Replace("\r\n", "\n").Split('\n'))
            {
                if (currentKey != null)
                {
                    if (rawLine.StartsWith("  ") || rawLine.Length == 0)
                    {
                        if (block.Length > 0) block.AppendLine();
                        block.Append(rawLine.Length >= 2 ? rawLine.Substring(2) : "");
                        continue;
                    }
                    map[currentKey] = block.ToString().TrimEnd();
                    currentKey = null;
                    block.Clear();
                }
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                string k = line.Substring(0, colon).Trim();
                string val = line.Substring(colon + 1).Trim();
                if (val == "|")
                {
                    currentKey = k;
                    block.Clear();
                }
                else
                {
                    if ((val.StartsWith("\"") && val.EndsWith("\"")) || (val.StartsWith("'") && val.EndsWith("'")))
                        if (val.Length >= 2) val = val.Substring(1, val.Length - 2);
                    map[k] = val;
                }
            }
            if (currentKey != null) map[currentKey] = block.ToString().TrimEnd();
            return map;
        }

        public static string Sha256File(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static async Task<CheckResult> CheckRemoteAsync(string serverRoot, string baseDir)
        {
            var res = new CheckResult();
            var local = LoadLocalVersion(baseDir);
            res.InstalledVersion = local.Version;
            res.InstalledCommit = local.Commit;
            res.GamePresent = File.Exists(GameExe(baseDir));

            // 1. Live server health/version
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8)))
                using (var resp = await Http.GetAsync(serverRoot + "api/version", cts.Token).ConfigureAwait(false))
                {
                    if (resp.IsSuccessStatusCode)
                    {
                        string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        res.ServerOnline = true;
                        res.ServerBuild = ReadJsonString(body, "build") ?? "";
                        res.ServerCommit = ReadJsonString(body, "commit") ?? "";
                    }
                }
            }
            catch { res.ServerOnline = false; }

            // 2. Native client update manifest
            string releasedAt = null;
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                using (var resp = await Http.GetAsync(serverRoot + "download/native-latest.yml", cts.Token).ConfigureAwait(false))
                {
                    if (resp.IsSuccessStatusCode)
                    {
                        string yml = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var d = ParseSimpleYml(yml);
                        d.TryGetValue("version", out res.RemoteVersion);
                        d.TryGetValue("releasedAt", out releasedAt);
                        d.TryGetValue("commit", out res.RemoteCommit);
                        d.TryGetValue("file", out res.RemoteFile);
                        d.TryGetValue("sha256", out res.RemoteSha256);
                        d.TryGetValue("notes", out res.RemoteNotes);
                        d.TryGetValue("launcherFile", out res.RemoteLauncherFile);
                        d.TryGetValue("launcherSha256", out res.RemoteLauncherSha256);
                        string sizeStr;
                        if (d.TryGetValue("size", out sizeStr)) long.TryParse(sizeStr, out res.RemoteSize);

                        if (!string.IsNullOrEmpty(res.RemoteFile) &&
                            Regex.IsMatch(res.RemoteFile, @"^[\w.\-]+\.zip$") &&
                            !string.IsNullOrEmpty(res.RemoteSha256) &&
                            Regex.IsMatch(res.RemoteSha256, @"^[a-fA-F0-9]{64}$"))
                        {
                            res.ManifestOk = true;
                            bool sameCommit = !string.IsNullOrEmpty(res.InstalledCommit) &&
                                string.Equals(res.InstalledCommit, res.RemoteCommit, StringComparison.OrdinalIgnoreCase);
                            res.UpdateAvailable = !res.GamePresent || !sameCommit;

                            if (!string.IsNullOrEmpty(res.RemoteLauncherFile) &&
                                Regex.IsMatch(res.RemoteLauncherFile, @"^[\w.\-]+\.exe$") &&
                                !string.IsNullOrEmpty(res.RemoteLauncherSha256) &&
                                Regex.IsMatch(res.RemoteLauncherSha256, @"^[a-fA-F0-9]{64}$"))
                            {
                                string selfPath = Assembly.GetExecutingAssembly().Location;
                                if (File.Exists(selfPath))
                                {
                                    string selfSha = Sha256File(selfPath);
                                    res.LauncherUpdateAvailable = !string.Equals(selfSha, res.RemoteLauncherSha256, StringComparison.OrdinalIgnoreCase);
                                }
                            }
                        }
                        else
                        {
                            res.ManifestError = "Update manifest missing file or SHA-256.";
                        }
                    }
                    else
                    {
                        res.ManifestError = "No update manifest published yet (HTTP " + (int)resp.StatusCode + ").";
                    }
                }
            }
            catch (Exception ex)
            {
                res.ManifestError = "Update check failed: " + ex.Message;
            }

            // 3. Show the same newest-first timeline as the website and Dockbot.
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8)))
                using (var resp = await Http.GetAsync(serverRoot + "download/launcher-news.yml", cts.Token).ConfigureAwait(false))
                {
                    if (resp.IsSuccessStatusCode)
                    {
                        string newsText = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        res.News.AddRange(ParseLauncherNewsJson(newsText));
                    }
                }
            }
            catch { }

            // During publication the manifest can arrive before the shared timeline.
            bool hasCurrent = false;
            if (!string.IsNullOrEmpty(res.RemoteVersion) && res.News.Count > 0)
                foreach (NewsEntry entry in res.News[0].Entries)
                    if (entry.Title.StartsWith(res.RemoteVersion + " ", StringComparison.OrdinalIgnoreCase))
                        hasCurrent = true;
            if (!hasCurrent && !string.IsNullOrWhiteSpace(res.RemoteNotes))
            {
                var latest = new NewsGroup { DateLabel = releasedAt != null && releasedAt.Length >= 10
                    ? FormatDateLabel(releasedAt.Substring(0, 10)) : "LATEST UPDATE" };
                latest.Entries.Add(new NewsEntry
                {
                    Title = "Latest patch (" + (res.RemoteVersion ?? res.RemoteCommit ?? "current") + ")",
                    Body = Regex.Replace(res.RemoteNotes.Trim(), @"(^|\r?\n)\s*-\s*", "$1")
                });
                res.News.Insert(0, latest);
            }

            return res;
        }

        public static async Task DownloadAndInstallAsync(
            string serverRoot,
            string baseDir,
            CheckResult info,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            if (!info.ManifestOk) throw new InvalidOperationException("No valid update manifest available.");
            string updateRoot = Path.Combine(baseDir, "_update");
            string zipPath = Path.Combine(updateRoot, "payload.zip");
            string stagedDir = Path.Combine(updateRoot, "staged");
            string backupDir = Path.Combine(updateRoot, "backup");
            string gameDir = GameDir(baseDir);

            StopRunningGameProcesses(gameDir);

            RetryIo(() => { if (Directory.Exists(updateRoot)) Directory.Delete(updateRoot, true); });
            Directory.CreateDirectory(updateRoot);

            string url = serverRoot + "download/" + info.RemoteFile;
            onProgress(2, "Connecting to " + serverRoot + "...");
            using (var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? info.RemoteSize;
                using (var input = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var output = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    byte[] buf = new byte[81920];
                    long done = 0;
                    var sw = Stopwatch.StartNew();
                    int read;
                    while ((read = await input.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                    {
                        await output.WriteAsync(buf, 0, read, ct).ConfigureAwait(false);
                        done += read;
                        if (sw.ElapsedMilliseconds >= 120 || done == total)
                        {
                            double mbDone = done / (1024.0 * 1024.0);
                            double mbTot = total > 0 ? total / (1024.0 * 1024.0) : 0;
                            int pct = total > 0 ? (int)Math.Min(78, Math.Max(3, (done * 78) / total)) : 35;
                            string msg = total > 0
                                ? string.Format("Downloading update... {0:0.0} / {1:0.0} MB", mbDone, mbTot)
                                : string.Format("Downloading update... {0:0.0} MB", mbDone);
                            onProgress(pct, msg);
                            sw.Restart();
                        }
                    }
                }
            }

            onProgress(80, "Verifying SHA-256 integrity...");
            string actualSha = Sha256File(zipPath);
            if (!string.Equals(actualSha, info.RemoteSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Download integrity check failed (SHA-256 mismatch).");

            onProgress(84, "Extracting update files...");
            Directory.CreateDirectory(stagedDir);
            ZipFile.ExtractToDirectory(zipPath, stagedDir);

            string payloadRoot = stagedDir;
            if (!File.Exists(Path.Combine(payloadRoot, "QUB3-Native.exe")))
            {
                string[] subdirs = Directory.GetDirectories(stagedDir);
                if (subdirs.Length == 1 && File.Exists(Path.Combine(subdirs[0], "QUB3-Native.exe")))
                    payloadRoot = subdirs[0];
            }
            if (!File.Exists(Path.Combine(payloadRoot, "QUB3-Native.exe")))
                throw new InvalidOperationException("Update archive is missing QUB3-Native.exe.");

            onProgress(93, "Installing update...");
            StopRunningGameProcesses(gameDir);
            bool backedUp = false;
            try
            {
                if (Directory.Exists(gameDir))
                {
                    RetryIo(() => Directory.Move(gameDir, backupDir));
                    backedUp = true;
                }
                RetryIo(() => Directory.Move(payloadRoot, gameDir));
                SaveLocalVersion(baseDir, info.RemoteVersion ?? "", info.RemoteCommit ?? "");
            }
            catch
            {
                if (backedUp && !Directory.Exists(gameDir) && Directory.Exists(backupDir))
                    try { RetryIo(() => Directory.Move(backupDir, gameDir)); } catch { }
                throw;
            }

            onProgress(98, "Cleaning up temporary files...");
            try { RetryIo(() => { if (Directory.Exists(updateRoot)) Directory.Delete(updateRoot, true); }, 3, 300); } catch { }
            onProgress(100, "Your desktop build is up to date.");
        }

        static void StopRunningGameProcesses(string gameDir)
        {
            var targets = new List<Process>();
            foreach (var proc in Process.GetProcessesByName("QUB3-Native"))
            {
                try
                {
                    if (proc.HasExited) continue;
                    string path = null;
                    try { path = proc.MainModule != null ? proc.MainModule.FileName : null; } catch { }
                    if (string.IsNullOrEmpty(path) || path.StartsWith(gameDir, StringComparison.OrdinalIgnoreCase))
                        targets.Add(proc);
                }
                catch { }
            }
            if (targets.Count == 0) return;

            foreach (var p in targets)
            {
                try { if (!p.HasExited) p.CloseMainWindow(); } catch { }
            }
            var waitUntil = DateTime.UtcNow.AddMilliseconds(1500);
            while (DateTime.UtcNow < waitUntil)
            {
                bool anyAlive = false;
                foreach (var p in targets)
                {
                    try { if (!p.HasExited) anyAlive = true; } catch { }
                }
                if (!anyAlive) break;
                Thread.Sleep(100);
            }
            foreach (var p in targets)
            {
                try
                {
                    if (!p.HasExited)
                    {
                        p.Kill();
                        p.WaitForExit(3000);
                    }
                }
                catch { }
                finally
                {
                    try { p.Dispose(); } catch { }
                }
            }
            Thread.Sleep(250);
        }

        static void RetryIo(Action action, int attempts = 6, int delayMs = 450)
        {
            Exception last = null;
            for (int i = 0; i < attempts; i++)
            {
                try
                {
                    action();
                    return;
                }
                catch (IOException ex) { last = ex; }
                catch (UnauthorizedAccessException ex) { last = ex; }
                Thread.Sleep(delayMs);
            }
            if (last != null) throw last;
        }

        public static async Task DownloadAndSelfUpdateLauncherAsync(
            string serverRoot,
            string baseDir,
            CheckResult info,
            Action<int, string> onProgress,
            CancellationToken ct,
            bool discordLogin)
        {
            if (!info.LauncherUpdateAvailable || string.IsNullOrEmpty(info.RemoteLauncherFile))
                throw new InvalidOperationException("No launcher update available.");
            string selfPath = Assembly.GetExecutingAssembly().Location;
            if (string.IsNullOrEmpty(selfPath) || !File.Exists(selfPath))
                throw new InvalidOperationException("Cannot locate running launcher executable.");

            string updateRoot = Path.Combine(baseDir, "_update");
            Directory.CreateDirectory(updateRoot);
            string newExe = Path.Combine(updateRoot, "QUB3-Launcher.new.exe");
            string swapCmd = Path.Combine(updateRoot, "swap-launcher.cmd");

            string url = serverRoot + "download/" + info.RemoteLauncherFile;
            onProgress(10, "Downloading launcher update...");
            using (var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? 0;
                using (var input = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var output = new FileStream(newExe, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
                {
                    byte[] buf = new byte[65536];
                    long done = 0;
                    int read;
                    while ((read = await input.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                    {
                        await output.WriteAsync(buf, 0, read, ct).ConfigureAwait(false);
                        done += read;
                        int pct = total > 0 ? (int)Math.Min(80, Math.Max(12, 10 + (done * 70) / total)) : 50;
                        onProgress(pct, "Downloading launcher update...");
                    }
                }
            }

            onProgress(86, "Verifying launcher SHA-256...");
            string actualSha = Sha256File(newExe);
            if (!string.Equals(actualSha, info.RemoteLauncherSha256, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(newExe); } catch { }
                throw new InvalidOperationException("Launcher update SHA-256 verification failed.");
            }

            onProgress(95, "Restarting into updated QUB3 Launcher...");
            int pid = Process.GetCurrentProcess().Id;
            string script =
                "@echo off\r\n" +
                "setlocal\r\n" +
                "for /L %%i in (1,1,20) do (\r\n" +
                "  tasklist /FI \"PID eq " + pid + "\" 2>NUL | find /I \"" + pid + "\" >NUL\r\n" +
                "  if errorlevel 1 goto swap\r\n" +
                "  ping -n 2 127.0.0.1 >NUL\r\n" +
                ")\r\n" +
                ":swap\r\n" +
                "move /Y \"" + newExe + "\" \"" + selfPath + "\" >NUL\r\n" +
                "start \"\" \"" + selfPath + "\"" + (discordLogin ? " --discord-login" : "") + "\r\n" +
                "del \"%~f0\" >NUL 2>&1\r\n";
            File.WriteAllText(swapCmd, script, Encoding.ASCII);

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/C \"" + swapCmd + "\"",
                WorkingDirectory = baseDir,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                UseShellExecute = false
            };
            Process.Start(psi);
        }

        public static void CreateDesktopShortcut(string baseDir)
        {
            string exe = Assembly.GetExecutingAssembly().Location;
            string ico = Path.Combine(baseDir, "QUB3.ico");
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnk = Path.Combine(desktop, "QUB3.lnk");
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new InvalidOperationException("WScript.Shell unavailable.");
            dynamic shell = Activator.CreateInstance(shellType);
            dynamic sc = shell.CreateShortcut(lnk);
            sc.TargetPath = exe;
            sc.WorkingDirectory = baseDir;
            sc.Description = "QUB3 Space Flight Launcher";
            sc.IconLocation = File.Exists(ico) ? (ico + ",0") : (exe + ",0");
            sc.Save();
        }
    }

    sealed class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }
    }

    sealed class LauncherForm : Form
    {
        // Classic wide QUB3 Launcher geometry + Dark Synthwave / Mint-Cyan polish
        const int WinW = 1060;
        const int WinH = 560;
        const int BarH = 86;
        const int DeckH = WinH - BarH; // 474
        const int NewsW = 346;
        const int HeroW = WinW - NewsW; // 714

        static readonly Color Bg = Color.FromArgb(10, 14, 22);
        static readonly Color NewsBg = Color.FromArgb(14, 19, 30);
        static readonly Color BarBg = Color.FromArgb(9, 13, 20);
        static readonly Color Divider = Color.FromArgb(34, 46, 62);
        static readonly Color Mint = Color.FromArgb(124, 240, 212);
        static readonly Color MintHover = Color.FromArgb(160, 250, 228);
        static readonly Color Magenta = Color.FromArgb(255, 77, 184);
        static readonly Color Cyan = Color.FromArgb(72, 224, 248);
        static readonly Color Gold = Color.FromArgb(255, 194, 96);
        static readonly Color Danger = Color.FromArgb(255, 78, 106);
        static readonly Color Ink = Color.FromArgb(238, 244, 248);
        static readonly Color InkDim = Color.FromArgb(146, 164, 180);
        static readonly Color InkMuted = Color.FromArgb(104, 124, 142);

        readonly string baseDir;
        readonly string serverUrl;
        readonly bool customServer;
        readonly string screenshotPath;
        CheckResult latest;
        CancellationTokenSource busyCts;
        bool busy;
        int activeTab; // 0 = v33 Out Now, 1 = Cloud fishing, 2 = Unity port
        int hoverTab = -1;

        Image iconImg, v33Img, fishingImg, unityImg;
        DoubleBufferedPanel heroPanel;
        Panel newsFeedHost;
        Label serverDot, serverStateLbl, buildVerLbl, statusLbl, pctLbl;
        Panel progressTrack, progressFill;
        enum AuthState { SignedOut, Busy, SignedIn }

        Button playBtn, checkBtn, shortcutBtn, repairBtn;
        Label sidebarHeading;
        Panel authPanel, accountCard;
        Label authMsgLbl, authCallsignLbl, accountUserLbl, discordLinkedBadge;
        TextBox authUserBox, authPassBox, authCallsignBox;
        CheckBox authRememberChk;
        LinkLabel authModeLink, logoutLink;
        Button authSubmitBtn, authDiscordBtn, authCancelBtn, cardLinkDiscordBtn;
        bool authSignupMode;
        AuthState authState = AuthState.SignedOut;
        Rectangle[] tabRects = new Rectangle[3];
        static readonly string[] TabNames = { "v33 Out Now", "Cloud fishing", "Unity port" };
        int progressPct;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        string sessionCookie;
        string signedInUser;
        bool signedInDiscordLinked;
        string pendingDiscordProof;
        string pendingDiscordHandle;
        DateTime pendingDiscordUntil;
        CancellationTokenSource discordCts;

        static string SessionFilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QUB3");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "launcher-session.dat");
            }
        }

        static void SaveSessionCookie(string sid)
        {
            try
            {
                if (string.IsNullOrEmpty(sid)) { ClearSavedSessionCookie(); return; }
                byte[] plain = Encoding.UTF8.GetBytes(sid);
                byte[] enc = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
                File.WriteAllBytes(SessionFilePath, enc);
            }
            catch { }
        }

        static string LoadSavedSessionCookie()
        {
            try
            {
                if (!File.Exists(SessionFilePath)) return null;
                byte[] enc = File.ReadAllBytes(SessionFilePath);
                byte[] plain = ProtectedData.Unprotect(enc, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain).Trim();
            }
            catch { return null; }
        }

        static void ClearSavedSessionCookie()
        {
            try { if (File.Exists(SessionFilePath)) File.Delete(SessionFilePath); } catch { }
        }

        static string ExtractSessionCookie(HttpResponseMessage resp)
        {
            IEnumerable<string> vals;
            if (!resp.Headers.TryGetValues("Set-Cookie", out vals)) return null;
            foreach (string v in vals)
            {
                var m = Regex.Match(v, @"(?:^|;\s*)qub3_sess=([^;]+)");
                if (m.Success) return m.Groups[1].Value.Trim();
            }
            return null;
        }

        async Task RestoreSavedSessionAsync()
        {
            string saved = LoadSavedSessionCookie();
            if (string.IsNullOrEmpty(saved)) return;
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
                {
                    var req = new HttpRequestMessage(HttpMethod.Get, serverUrl + "api/account/me");
                    req.Headers.Add("Cookie", "qub3_sess=" + saved);
                    var resp = await http.SendAsync(req);
                    if (!resp.IsSuccessStatusCode) { ClearSavedSessionCookie(); return; }
                    string json = await resp.Content.ReadAsStringAsync();
                    if (!JsonBool(json, "signedIn")) { ClearSavedSessionCookie(); return; }
                    string u = JsonString(json, "user");
                    if (!string.IsNullOrEmpty(u))
                    {
                        sessionCookie = saved;
                        signedInUser = u;
                        signedInDiscordLinked = JsonBool(json, "discord");
                        UpdateAccountUi();
                    }
                }
            }
            catch { }
        }

        void BringLauncherToFront()
        {
            if (InvokeRequired) { BeginInvoke((Action)BringLauncherToFront); return; }
            try
            {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                TopMost = true;
                Activate();
                BringToFront();
                TopMost = false;
            }
            catch { }
        }

        void SetAuthNotice(string text, Color color)
        {
            if (InvokeRequired) { BeginInvoke((Action)(() => SetAuthNotice(text, color))); return; }
            if (authMsgLbl != null)
            {
                authMsgLbl.Text = text ?? "";
                authMsgLbl.ForeColor = color;
            }
        }

        void UpdateAccountUi()
        {
            if (InvokeRequired) { BeginInvoke((Action)UpdateAccountUi); return; }
            bool signedIn = !string.IsNullOrEmpty(sessionCookie) && !string.IsNullOrEmpty(signedInUser);
            bool isBusy = authState == AuthState.Busy;
            if (!isBusy) authState = signedIn ? AuthState.SignedIn : AuthState.SignedOut;

            if (sidebarHeading != null)
                sidebarHeading.Text = signedIn ? "Game news" : (authSignupMode ? "Create account" : "Sign in");

            if (authPanel != null)
            {
                authPanel.Visible = !signedIn;
                if (!signedIn)
                {
                    authUserBox.Enabled = !isBusy;
                    authPassBox.Enabled = !isBusy;
                    authCallsignBox.Enabled = !isBusy;
                    authRememberChk.Enabled = !isBusy;
                    authModeLink.Enabled = !isBusy;
                    authSubmitBtn.Enabled = !isBusy;
                    authSubmitBtn.Text = isBusy && discordCts == null
                        ? (authSignupMode ? "Creating account…" : "Signing in…")
                        : (authSignupMode ? "CREATE ACCOUNT" : "LOG IN");
                    authDiscordBtn.Visible = DiscordAvailable && discordCts == null;
                    authDiscordBtn.Enabled = !isBusy;
                    authCancelBtn.Visible = discordCts != null;
                    authCancelBtn.Enabled = discordCts != null;
                    authCallsignLbl.Visible = authSignupMode;
                    authCallsignBox.Visible = authSignupMode;
                    int y = authSignupMode ? 226 : 176;
                    authRememberChk.Location = new Point(18, y);
                    authModeLink.Location = new Point(206, y + 2);
                    authSubmitBtn.Location = new Point(18, y + 32);
                    authDiscordBtn.Location = new Point(18, y + 92);
                    authCancelBtn.Location = new Point(18, y + 92);
                }
            }

            if (accountCard != null)
            {
                accountCard.Visible = signedIn;
                if (signedIn)
                {
                    accountUserLbl.Text = "●  " + signedInUser;
                    logoutLink.Enabled = !isBusy;
                    bool showLinkBtn = !signedInDiscordLinked && DiscordAvailable;
                    cardLinkDiscordBtn.Visible = showLinkBtn;
                    cardLinkDiscordBtn.Enabled = !isBusy || discordCts != null;
                    cardLinkDiscordBtn.Text = isBusy && discordCts != null ? "Waiting… (Cancel)" : "Link Discord";
                    discordLinkedBadge.Visible = signedInDiscordLinked;
                }
            }

            if (newsFeedHost != null)
            {
                newsFeedHost.Visible = signedIn;
                if (signedIn)
                {
                    newsFeedHost.Location = new Point(4, 140);
                    newsFeedHost.Size = new Size(NewsW - 8, DeckH - 146);
                }
            }

            if (playBtn != null && latest != null && !latest.LauncherUpdateAvailable && !latest.UpdateAvailable && latest.GamePresent)
            {
                if (signedIn && !isBusy)
                {
                    playBtn.Enabled = true;
                    playBtn.Text = "▶   PLAY";
                    playBtn.BackColor = Mint;
                    playBtn.ForeColor = Color.FromArgb(10, 18, 24);
                }
                else
                {
                    playBtn.Enabled = false;
                    playBtn.Text = isBusy ? "SIGNING IN…" : "SIGN IN TO PLAY";
                    playBtn.BackColor = Color.FromArgb(26, 36, 52);
                    playBtn.ForeColor = InkMuted;
                }
            }
        }

        async Task SignOutLauncherAsync()
        {
            if (authState == AuthState.Busy) return;
            string sid = sessionCookie;
            sessionCookie = null;
            signedInUser = null;
            signedInDiscordLinked = false;
            pendingDiscordProof = null;
            pendingDiscordHandle = null;
            pendingDiscordUntil = default(DateTime);
            authState = AuthState.SignedOut;
            ClearSavedSessionCookie();
            if (authPassBox != null) authPassBox.Text = "";
            SetAuthNotice("Signed out. Log in below to play.", InkDim);
            UpdateAccountUi();
            statusLbl.ForeColor = InkDim;
            statusLbl.Text = "Signed out.";
            if (!string.IsNullOrEmpty(sid))
            {
                try
                {
                    using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                    {
                        var req = new HttpRequestMessage(HttpMethod.Post, serverUrl + "api/account/logout");
                        req.Headers.Add("Cookie", "qub3_sess=" + sid);
                        req.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                        await http.SendAsync(req);
                    }
                }
                catch { }
            }
        }

        void ApplyDarkTitleBar()
        {
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            }
            catch { }
        }

        public LauncherForm(string baseDir, string cliServer, string screenshotPath, int initialTab, bool discordLogin = false)
        {
            this.baseDir = baseDir;
            this.screenshotPath = screenshotPath;
            this.activeTab = Math.Max(0, Math.Min(2, initialTab));
            serverUrl = Program.DefaultServer;
            if (!string.IsNullOrEmpty(cliServer))
            {
                try
                {
                    serverUrl = LauncherCore.NormalizeServer(cliServer);
                    customServer = true;
                }
                catch { }
            }

            Text = "QUB3 Launcher";
            ClientSize = new Size(WinW, WinH);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Bg;
            ForeColor = Ink;
            DoubleBuffered = true;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            try
            {
                string ico = Path.Combine(baseDir, "QUB3.ico");
                if (File.Exists(ico)) Icon = new Icon(ico);
                else Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            }
            catch { }

            iconImg = LoadEmbeddedImage("QUB3-Icon.png");
            v33Img = LoadEmbeddedImage("v33-megastructure.jpg");
            fishingImg = LoadEmbeddedImage("cloud-fishing.png");
            unityImg = LoadEmbeddedImage("unity-port.png");

            BuildUi();
            HandleCreated += (s, e) => ApplyDarkTitleBar();
            Shown += async (s, e) =>
            {
                await RestoreSavedSessionAsync();
                await RefreshAsync();
                UpdateAccountUi();
                if (!string.IsNullOrEmpty(screenshotPath))
                {
                    await Task.Delay(350);
                    CaptureForm(screenshotPath);
                    Close();
                }
                else if (discordLogin && DiscordAvailable && latest != null && !latest.LauncherUpdateAvailable)
                {
                    // Resume once after a verified launcher update. Avoid a restart loop on failed replacement.
                    await OnPlayOrUpdateAsync(true);
                }
            };
        }

        void CaptureForm(string path)
        {
            try
            {
                using (var bmp = new Bitmap(ClientSize.Width, ClientSize.Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch { }
        }

        Image LoadEmbeddedImage(string name)
        {
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (stream != null) return Image.FromStream(stream);
                }
            }
            catch { }
            try
            {
                string p = Path.Combine(baseDir, name);
                if (File.Exists(p)) return Image.FromFile(p);
            }
            catch { }
            return null;
        }

        void BuildUi()
        {
            var tip = new ToolTip();

            // 1. LEFT HERO PANEL (714 x 474)
            heroPanel = new DoubleBufferedPanel
            {
                Location = new Point(0, 0),
                Size = new Size(HeroW, DeckH),
                BackColor = Bg
            };
            heroPanel.Paint += PaintHero;
            heroPanel.MouseMove += (s, e) =>
            {
                int found = -1;
                for (int i = 0; i < tabRects.Length; i++)
                    if (tabRects[i].Contains(e.Location)) { found = i; break; }
                if (found != hoverTab)
                {
                    hoverTab = found;
                    heroPanel.Cursor = found >= 0 ? Cursors.Hand : Cursors.Default;
                    heroPanel.Invalidate();
                }
            };
            heroPanel.MouseLeave += (s, e) =>
            {
                if (hoverTab >= 0) { hoverTab = -1; heroPanel.Cursor = Cursors.Default; heroPanel.Invalidate(); }
            };
            heroPanel.MouseClick += (s, e) =>
            {
                for (int i = 0; i < tabRects.Length; i++)
                {
                    if (tabRects[i].Contains(e.Location))
                    {
                        if (activeTab != i)
                        {
                            activeTab = i;
                            heroPanel.Invalidate();
                        }
                        break;
                    }
                }
            };
            Controls.Add(heroPanel);

            // 2. RIGHT NEWS SIDEBAR (346 x 474)
            var newsSidebar = new Panel
            {
                Location = new Point(HeroW, 0),
                Size = new Size(NewsW, DeckH),
                BackColor = NewsBg
            };
            newsSidebar.Paint += (s, e) =>
            {
                using (var pen = new Pen(Divider, 1))
                {
                    e.Graphics.DrawLine(pen, 0, 0, 0, DeckH);
                    e.Graphics.DrawLine(pen, 20, 56, NewsW - 20, 56);
                }
            };

            sidebarHeading = new Label
            {
                Text = "Sign in",
                Location = new Point(22, 14),
                AutoSize = true,
                Font = new Font("Segoe UI", 16f, FontStyle.Bold),
                ForeColor = Ink,
                BackColor = Color.Transparent
            };
            newsSidebar.Controls.Add(sidebarHeading);

            shortcutBtn = MakeGhostIconButton("Icon", new Point(NewsW - 118, 16), new Size(46, 26));
            shortcutBtn.Click += (s, e) => OnCreateShortcut();
            tip.SetToolTip(shortcutBtn, "Create QUB3 Desktop shortcut with floating cube icon");
            newsSidebar.Controls.Add(shortcutBtn);

            repairBtn = MakeGhostIconButton("Repair", new Point(NewsW - 68, 16), new Size(50, 26));
            repairBtn.Click += async (s, e) => await OnForceRepairAsync();
            tip.SetToolTip(repairBtn, "Re-download & verify game files");
            newsSidebar.Controls.Add(repairBtn);

            // GW2-style inline Sign-In / Create Account panel (shown when signed out; zero popups)
            authPanel = new Panel
            {
                Location = new Point(4, 62),
                Size = new Size(NewsW - 8, DeckH - 68),
                BackColor = NewsBg
            };
            authMsgLbl = new Label
            {
                Text = "Sign in with your QUB3 account or Discord to play.",
                Location = new Point(18, 10),
                Size = new Size(NewsW - 44, 38),
                Font = new Font("Segoe UI", 9f),
                ForeColor = InkDim
            };
            var uLbl = new Label { Text = "USERNAME", Location = new Point(18, 54), Size = new Size(NewsW - 44, 16), Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = InkMuted };
            authUserBox = new TextBox { Location = new Point(18, 72), Size = new Size(NewsW - 44, 26), BackColor = Color.FromArgb(16, 24, 36), ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10f) };
            var pLbl = new Label { Text = "PASSWORD", Location = new Point(18, 108), Size = new Size(NewsW - 44, 16), Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = InkMuted };
            authPassBox = new TextBox { Location = new Point(18, 126), Size = new Size(NewsW - 44, 26), BackColor = Color.FromArgb(16, 24, 36), ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10f), UseSystemPasswordChar = true };
            authCallsignLbl = new Label { Text = "PILOT CALLSIGN", Location = new Point(18, 162), Size = new Size(NewsW - 44, 16), Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = InkMuted, Visible = false };
            authCallsignBox = new TextBox { Location = new Point(18, 180), Size = new Size(NewsW - 44, 26), BackColor = Color.FromArgb(16, 24, 36), ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10f), Visible = false };
            authRememberChk = new CheckBox { Text = "Remember me", Checked = true, Location = new Point(18, 176), Size = new Size(140, 22), ForeColor = InkDim };
            authModeLink = new LinkLabel { Text = "Create account", Location = new Point(206, 178), Size = new Size(114, 20), LinkColor = Cyan, ActiveLinkColor = Mint, TextAlign = ContentAlignment.MiddleRight };
            authSubmitBtn = new Button { Text = "LOG IN", Location = new Point(18, 208), Size = new Size(NewsW - 44, 40), BackColor = Mint, ForeColor = Color.FromArgb(10, 18, 24), FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), Cursor = Cursors.Hand };
            authSubmitBtn.FlatAppearance.BorderSize = 0;
            authDiscordBtn = new Button { Text = "Sign in with Discord", Location = new Point(18, 268), Size = new Size(NewsW - 44, 38), BackColor = Color.FromArgb(68, 79, 191), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 10f, FontStyle.Bold), Cursor = Cursors.Hand };
            authDiscordBtn.FlatAppearance.BorderSize = 1;
            authDiscordBtn.FlatAppearance.BorderColor = Color.FromArgb(119, 129, 255);
            authCancelBtn = new Button { Text = "Cancel Discord Sign-In", Location = new Point(18, 268), Size = new Size(NewsW - 44, 38), BackColor = Color.FromArgb(56, 30, 44), ForeColor = Danger, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Cursor = Cursors.Hand, Visible = false };
            authCancelBtn.FlatAppearance.BorderSize = 1;
            authCancelBtn.FlatAppearance.BorderColor = Danger;

            authModeLink.Click += (s, e) =>
            {
                if (authState == AuthState.Busy) return;
                authSignupMode = !authSignupMode;
                authModeLink.Text = authSignupMode ? "Back to sign in" : "Create account";
                UpdateAccountUi();
            };
            authSubmitBtn.Click += async (s, e) => await SubmitCredentialsAsync();
            authPassBox.KeyDown += async (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SubmitCredentialsAsync(); } };
            authDiscordBtn.Click += async (s, e) => await OnDiscordSignInAsync();
            authCancelBtn.Click += (s, e) => { if (discordCts != null) discordCts.Cancel(); };
            authPanel.Controls.AddRange(new Control[] { authMsgLbl, uLbl, authUserBox, pLbl, authPassBox, authCallsignLbl, authCallsignBox, authRememberChk, authModeLink, authSubmitBtn, authDiscordBtn, authCancelBtn });
            newsSidebar.Controls.Add(authPanel);

            // Signed-in Account Card at top of right sidebar (replaces login form once authenticated)
            accountCard = new Panel
            {
                Location = new Point(14, 66),
                Size = new Size(NewsW - 28, 66),
                BackColor = Color.FromArgb(16, 25, 38),
                Visible = false
            };
            accountCard.Paint += (s, e) =>
            {
                using (var pen = new Pen(Divider, 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, accountCard.Width - 1, accountCard.Height - 1);
            };
            accountUserLbl = new Label { Text = "●  pilot", Location = new Point(12, 10), Size = new Size(200, 22), Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = Mint };
            logoutLink = new LinkLabel { Text = "Log out", Location = new Point(accountCard.Width - 76, 12), Size = new Size(64, 18), LinkColor = InkDim, ActiveLinkColor = Danger, TextAlign = ContentAlignment.MiddleRight };
            logoutLink.Click += async (s, e) => await SignOutLauncherAsync();
            cardLinkDiscordBtn = new Button { Text = "Link Discord", Location = new Point(12, 35), Size = new Size(132, 24), BackColor = Color.FromArgb(68, 79, 191), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Cursor = Cursors.Hand };
            cardLinkDiscordBtn.FlatAppearance.BorderSize = 0;
            cardLinkDiscordBtn.Click += async (s, e) =>
            {
                if (discordCts != null) { discordCts.Cancel(); return; }
                await OnDiscordSignInAsync();
            };
            discordLinkedBadge = new Label { Text = "✓  Discord linked", Location = new Point(12, 37), Size = new Size(180, 20), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Cyan, Visible = false };
            accountCard.Controls.AddRange(new Control[] { accountUserLbl, logoutLink, cardLinkDiscordBtn, discordLinkedBadge });
            newsSidebar.Controls.Add(accountCard);

            newsFeedHost = new Panel
            {
                Location = new Point(4, 140),
                Size = new Size(NewsW - 8, DeckH - 146),
                BackColor = NewsBg,
                AutoScroll = true,
                Visible = false
            };
            newsSidebar.Controls.Add(newsFeedHost);
            Controls.Add(newsSidebar);

            // 3. BOTTOM LAUNCH BAR (1060 x 86)
            var bar = new Panel
            {
                Location = new Point(0, DeckH),
                Size = new Size(WinW, BarH),
                BackColor = BarBg
            };
            bar.Paint += (s, e) =>
            {
                using (var pen = new Pen(Divider, 1))
                {
                    e.Graphics.DrawLine(pen, 0, 0, WinW, 0);
                    e.Graphics.DrawLine(pen, 192, 18, 192, BarH - 18);
                }
            };

            var srvEyebrow = new Label
            {
                Text = "GAME SERVER",
                Location = new Point(24, 20),
                AutoSize = true,
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                ForeColor = InkMuted
            };
            bar.Controls.Add(srvEyebrow);

            serverDot = new Label
            {
                Text = "●",
                Location = new Point(22, 38),
                AutoSize = true,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = Gold
            };
            bar.Controls.Add(serverDot);

            serverStateLbl = new Label
            {
                Text = "Checking",
                Location = new Point(39, 37),
                Size = new Size(140, 24),
                Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
                ForeColor = Ink
            };
            bar.Controls.Add(serverStateLbl);

            // Center build + progress section
            var buildEyebrow = new Label
            {
                Text = "DESKTOP BUILD",
                Location = new Point(216, 18),
                AutoSize = true,
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                ForeColor = InkMuted
            };
            bar.Controls.Add(buildEyebrow);

            buildVerLbl = new Label
            {
                Text = "—",
                Location = new Point(304, 17),
                Size = new Size(220, 18),
                Font = new Font("Consolas", 8.5f, FontStyle.Bold),
                ForeColor = Ink
            };
            bar.Controls.Add(buildVerLbl);

            int progressRight = DiscordAvailable ? 576 : 784;
            checkBtn = new Button
            {
                Text = "↻",
                Location = new Point(progressRight - 28, 12),
                Size = new Size(30, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = BarBg,
                ForeColor = InkDim,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 12f, FontStyle.Bold)
            };
            checkBtn.FlatAppearance.BorderSize = 0;
            checkBtn.FlatAppearance.MouseOverBackColor = Color.FromArgb(24, 34, 48);
            checkBtn.Click += async (s, e) => await RefreshAsync();
            tip.SetToolTip(checkBtn, "Check for updates");
            bar.Controls.Add(checkBtn);

            statusLbl = new Label
            {
                Text = "Checking for updates...",
                Location = new Point(216, 39),
                Size = new Size(progressRight - 274, 20),
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                ForeColor = InkDim
            };
            bar.Controls.Add(statusLbl);

            pctLbl = new Label
            {
                Text = "",
                Location = new Point(progressRight - 58, 39),
                Size = new Size(58, 20),
                TextAlign = ContentAlignment.MiddleRight,
                Font = new Font("Consolas", 8.5f, FontStyle.Bold),
                ForeColor = Mint
            };
            bar.Controls.Add(pctLbl);

            progressTrack = new Panel
            {
                Location = new Point(216, 65),
                Size = new Size(progressRight - 216, 4),
                BackColor = Color.FromArgb(26, 36, 50)
            };
            progressFill = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(0, 4),
                BackColor = Mint
            };
            progressTrack.Controls.Add(progressFill);
            bar.Controls.Add(progressTrack);

            // Right primary PLAY / UPDATE button (bottom bar stays clean & uncluttered)
            playBtn = new Button
            {
                Text = "▶   PLAY",
                UseMnemonic = false,
                Location = new Point(814, 19),
                Size = new Size(222, 48),
                FlatStyle = FlatStyle.Flat,
                BackColor = Mint,
                ForeColor = Color.FromArgb(10, 18, 24),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 12f, FontStyle.Bold)
            };
            playBtn.FlatAppearance.BorderSize = 0;
            playBtn.FlatAppearance.MouseOverBackColor = MintHover;
            playBtn.FlatAppearance.MouseDownBackColor = Mint;
            playBtn.Click += async (s, e) => await OnPlayOrUpdateAsync();
            bar.Controls.Add(playBtn);

            Controls.Add(bar);
        }

        Button MakeGhostIconButton(string text, Point loc, Size size)
        {
            var b = new Button
            {
                Text = text,
                Location = loc,
                Size = size,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(20, 28, 42),
                ForeColor = InkDim,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold)
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = Divider;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(32, 44, 64);
            return b;
        }

        void PaintHero(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Rectangle full = new Rectangle(0, 0, HeroW, DeckH);
            Rectangle artArea = new Rectangle(0, 0, HeroW, DeckH - 44);

            Image activeImg = activeTab == 0 ? v33Img : activeTab == 1 ? fishingImg : unityImg;
            if (activeImg != null)
            {
                // Aspect-fill full-bleed cover for v33 Megastructure, Cloud Fishing, and Unity Port
                float scale = Math.Max((float)full.Width / activeImg.Width, (float)full.Height / activeImg.Height);
                int dw = (int)Math.Round(activeImg.Width * scale);
                int dh = (int)Math.Round(activeImg.Height * scale);
                int dx = (full.Width - dw) / 2;
                int dy = (full.Height - dh) / 2;
                g.DrawImage(activeImg, new Rectangle(dx, dy, dw, dh));

                // Sleek gradient vignette for crisp overlay copy
                using (var grad = new LinearGradientBrush(
                    new Rectangle(0, 0, HeroW, DeckH),
                    Color.FromArgb(activeTab == 2 ? 215 : 175, 8, 10, 22),
                    Color.FromArgb(activeTab == 2 ? 90 : 35, 8, 10, 22),
                    LinearGradientMode.Horizontal))
                {
                    g.FillRectangle(grad, full);
                }
                using (var bGrad = new LinearGradientBrush(
                    new Rectangle(0, DeckH - 220, HeroW, 220),
                    Color.FromArgb(0, 8, 12, 20),
                    Color.FromArgb(225, 8, 12, 20),
                    LinearGradientMode.Vertical))
                {
                    g.FillRectangle(bGrad, new Rectangle(0, DeckH - 220, HeroW, 220));
                }

                if (activeTab == 0)
                {
                    // v33 OUT NOW! hero overlay
                    using (var accentPen = new Pen(Cyan, 3))
                        g.DrawLine(accentPen, 42, 132, 42, 336);
                    using (var eyeFont = new Font("Segoe UI", 10.5f, FontStyle.Bold))
                    using (var titleFont = new Font("Segoe UI", 30f, FontStyle.Bold))
                    using (var bodyFont = new Font("Segoe UI", 11.5f, FontStyle.Regular))
                    using (var eyeBrush = new SolidBrush(Cyan))
                    using (var titleBrush = new SolidBrush(Ink))
                    using (var bodyBrush = new SolidBrush(Color.FromArgb(220, 232, 245)))
                    {
                        g.DrawString("v33 OUT NOW!  ·  MASSIVE EXPANSION", eyeFont, eyeBrush, 56, 132);
                        g.DrawString("Megastructures &\nNew Worlds", titleFont, titleBrush, 54, 158);
                        g.DrawString("10 monumental landmarks, bespoke sector skies, crafting, botany,\npilot studio, armored canisters, and 3D floating loot drops.",
                            bodyFont, bodyBrush, 56, 272);
                    }
                }
                else if (activeTab == 1)
                {
                    // Cloud fishing overlay (matches original launcher)
                    using (var accentPen = new Pen(Mint, 3))
                        g.DrawLine(accentPen, 42, 160, 42, 305);
                    using (var eyeFont = new Font("Segoe UI", 9.5f, FontStyle.Bold))
                    using (var titleFont = new Font("Segoe UI", 30f, FontStyle.Bold))
                    using (var bodyFont = new Font("Segoe UI", 12f, FontStyle.Regular))
                    using (var eyeBrush = new SolidBrush(Mint))
                    using (var titleBrush = new SolidBrush(Ink))
                    using (var bodyBrush = new SolidBrush(Color.FromArgb(210, 226, 236)))
                    {
                        g.DrawString("CLOUD FISHING", eyeFont, eyeBrush, 56, 160);
                        g.DrawString("Fishing the\nOuter Rim", titleFont, titleBrush, 54, 184);
                        g.DrawString("Follow the Hushkite into the gas clouds.", bodyFont, bodyBrush, 56, 294);
                    }
                }
                else
                {
                    // Unity Port hero overlay
                    using (var accentPen = new Pen(Magenta, 3))
                        g.DrawLine(accentPen, 42, 74, 42, 344);
                    using (var eyeFont = new Font("Segoe UI", 9.5f, FontStyle.Bold))
                    using (var titleFont = new Font("Segoe UI", 28f, FontStyle.Bold))
                    using (var subFont = new Font("Segoe UI", 11f, FontStyle.Regular))
                    using (var bulletTitleFont = new Font("Segoe UI", 10f, FontStyle.Bold))
                    using (var bulletBodyFont = new Font("Segoe UI", 9.5f, FontStyle.Regular))
                    using (var eyeBrush = new SolidBrush(Magenta))
                    using (var cyanBrush = new SolidBrush(Cyan))
                    using (var inkBrush = new SolidBrush(Ink))
                    using (var dimBrush = new SolidBrush(Color.FromArgb(205, 220, 235)))
                    {
                        g.DrawString("NATIVE WINDOWS CLIENT  ·  UNITY 6 ENGINE", eyeFont, eyeBrush, 58, 72);
                        g.DrawString("The Unity Port", titleFont, inkBrush, 56, 94);
                        g.DrawString("Rebuilt from the browser edition as a native Direct3D 11 Windows game\nwith full account, pilot, credit, and progression parity on qub3.dev.",
                            subFont, dimBrush, 58, 148);

                        string[,] items =
                        {
                            { "Ultra Graphics & 3440×1440 Native Support", "4K 4-cascade shadows, 8x MSAA, HDR bloom, dynamic thruster lights, and borderless ultrawide auto-detect." },
                            { "First-Person 3D Cockpit & Live Panels", "Full enclosed canopy with 5 real-time instrument displays, radar, and Now Playing strip." },
                            { "Custom UI Themes & Seamless Updates", "Dark Synthwave base theme with live color customization and automatic SHA-256 verified launcher updates." }
                        };
                        int y = 202;
                        for (int i = 0; i < 3; i++)
                        {
                            g.DrawString("▸  " + items[i, 0], bulletTitleFont, cyanBrush, 58, y);
                            g.DrawString(items[i, 1], bulletBodyFont, dimBrush, new RectangleF(76, y + 20, 560, 38));
                            y += 60;
                        }
                    }
                }
            }

            // Bottom strip inside left hero panel: QUB3 logo left + 3 tabs right
            int stripY = DeckH - 44;
            using (var stripBrush = new SolidBrush(Color.FromArgb(232, 9, 14, 22)))
                g.FillRectangle(stripBrush, 0, stripY, HeroW, 44);
            using (var topLine = new Pen(Color.FromArgb(140, 42, 58, 76), 1))
                g.DrawLine(topLine, 0, stripY, HeroW, stripY);

            // QUB3 cube icon + wordmark bottom-left
            if (iconImg != null)
                g.DrawImage(iconImg, new Rectangle(20, stripY + 10, 24, 24));
            using (var brandFont = new Font("Segoe UI", 12.5f, FontStyle.Bold))
            using (var whiteBrush = new SolidBrush(Ink))
            using (var threeBrush = new SolidBrush(Mint))
            {
                g.DrawString("QUB", brandFont, whiteBrush, 48, stripY + 10);
                g.DrawString("3", brandFont, threeBrush, 89, stripY + 10);
            }

            // Bottom-right feature tabs: Tester rewards | Cloud fishing | Unity port
            using (var tabFont = new Font("Segoe UI", 9f, FontStyle.Bold))
            {
                int rightX = HeroW - 20;
                for (int i = TabNames.Length - 1; i >= 0; i--)
                {
                    SizeF sz = g.MeasureString(TabNames[i], tabFont);
                    int w = (int)Math.Ceiling(sz.Width) + 14;
                    int x = rightX - w;
                    tabRects[i] = new Rectangle(x, stripY + 6, w, 32);
                    bool isActive = (i == activeTab);
                    bool isHover = (i == hoverTab);
                    Color fg = isActive ? Ink : isHover ? Color.FromArgb(205, 224, 236) : InkDim;
                    using (var tb = new SolidBrush(fg))
                        g.DrawString(TabNames[i], tabFont, tb, x + 7, stripY + 13);
                    if (isActive)
                    {
                        Color lineCol = (i == 2) ? Magenta : Mint;
                        using (var pen = new Pen(lineCol, 2))
                            g.DrawLine(pen, x + 5, stripY + 35, x + w - 5, stripY + 35);
                    }
                    rightX = x - 8;
                }
            }
        }

        void PopulateNewsFeed(List<NewsGroup> groups)
        {
            newsFeedHost.SuspendLayout();
            newsFeedHost.Controls.Clear();
            int y = 6;
            int contentW = NewsW - 44;

            if (groups == null || groups.Count == 0)
            {
                var empty = new Label
                {
                    Text = "No news entries available yet.",
                    Location = new Point(16, y),
                    Size = new Size(contentW, 24),
                    ForeColor = InkDim,
                    Font = new Font("Segoe UI", 9f)
                };
                newsFeedHost.Controls.Add(empty);
                newsFeedHost.ResumeLayout();
                return;
            }

            foreach (var grp in groups)
            {
                var dateLbl = new Label
                {
                    Text = grp.DateLabel,
                    Location = new Point(16, y),
                    Size = new Size(contentW, 18),
                    Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                    ForeColor = Cyan
                };
                newsFeedHost.Controls.Add(dateLbl);
                y += 22;

                foreach (var entry in grp.Entries)
                {
                    var titleLbl = new Label
                    {
                        Text = entry.Title,
                        UseMnemonic = false,
                        Location = new Point(16, y),
                        MaximumSize = new Size(contentW, 0),
                        AutoSize = true,
                        Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                        ForeColor = Ink
                    };
                    newsFeedHost.Controls.Add(titleLbl);
                    y += titleLbl.PreferredHeight + 4;

                    var bodyLbl = new Label
                    {
                        Text = entry.Body,
                        UseMnemonic = false,
                        Location = new Point(16, y),
                        MaximumSize = new Size(contentW, 0),
                        AutoSize = true,
                        Font = new Font("Segoe UI", 8.8f, FontStyle.Regular),
                        ForeColor = InkDim
                    };
                    newsFeedHost.Controls.Add(bodyLbl);
                    y += bodyLbl.PreferredHeight + 16;
                }
                y += 6;
            }

            newsFeedHost.ResumeLayout();
        }

        void SetProgress(int pct, string text)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => SetProgress(pct, text))); return; }
            progressPct = Math.Max(0, Math.Min(100, pct));
            progressFill.Width = (int)Math.Round(progressTrack.Width * (progressPct / 100.0));
            pctLbl.Text = (progressPct > 0 && progressPct < 100) ? (progressPct + "%") : "";
            if (text != null) statusLbl.Text = text;
        }

        void SetBusy(bool value)
        {
            busy = value;
            playBtn.Enabled = !value;
            if (authDiscordBtn != null) authDiscordBtn.Enabled = !value && authState != AuthState.Busy;
            checkBtn.Enabled = !value;
            repairBtn.Enabled = !value;
        }

        async Task RefreshAsync()
        {
            if (busy) return;
            SetBusy(true);
            statusLbl.ForeColor = InkDim;
            SetProgress(15, "Checking for updates...");
            try
            {
                latest = await LauncherCore.CheckRemoteAsync(serverUrl, baseDir);
                UpdateUiFromCheck(latest);
            }
            catch (Exception ex)
            {
                statusLbl.ForeColor = Danger;
                SetProgress(0, "Error: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        void UpdateUiFromCheck(CheckResult r)
        {
            if (r.ServerOnline)
            {
                serverDot.ForeColor = Mint;
                serverStateLbl.Text = "Online";
            }
            else
            {
                serverDot.ForeColor = Gold;
                serverStateLbl.Text = "Offline";
            }

            string verDisplay = !string.IsNullOrEmpty(r.InstalledVersion)
                ? r.InstalledVersion
                : (r.ManifestOk ? (r.RemoteVersion ?? r.RemoteCommit) : "—");
            buildVerLbl.Text = verDisplay;

            PopulateNewsFeed(r.News);

            if (r.LauncherUpdateAvailable && r.ManifestOk)
            {
                playBtn.Text = "↓   UPDATE LAUNCHER";
                playBtn.BackColor = Magenta;
                playBtn.ForeColor = Color.White;
                statusLbl.ForeColor = Gold;
                progressFill.BackColor = Magenta;
                SetProgress(0, "Update the launcher to continue.");
            }
            else if (r.UpdateAvailable && r.ManifestOk)
            {
                playBtn.Text = r.GamePresent ? "↓   UPDATE & PLAY" : "↓   DOWNLOAD & PLAY";
                playBtn.BackColor = Magenta;
                playBtn.ForeColor = Color.White;
                statusLbl.ForeColor = Gold;
                progressFill.BackColor = Magenta;
                SetProgress(0, r.GamePresent
                    ? "Update " + (r.RemoteVersion ?? r.RemoteCommit) + " is ready to install."
                    : "Ready to download QUB3 (" + (r.RemoteVersion ?? r.RemoteCommit) + ").");
            }
            else if (r.GamePresent)
            {
                statusLbl.ForeColor = InkDim;
                progressFill.BackColor = Mint;
                SetProgress(100, "Your desktop build is up to date.");
                UpdateAccountUi();
            }
            else
            {
                playBtn.Text = "↓   DOWNLOAD";
                playBtn.BackColor = Magenta;
                playBtn.ForeColor = Color.White;
                statusLbl.ForeColor = Gold;
                progressFill.BackColor = Magenta;
                SetProgress(0, "Game files not found locally. Click Download to install.");
            }
        }

        bool DiscordAvailable
        {
            get { return string.Equals(serverUrl, Program.DefaultServer, StringComparison.OrdinalIgnoreCase); }
        }

        async Task OnPlayOrUpdateAsync(bool discordLogin = false)
        {
            if (busy || (discordLogin && !DiscordAvailable)) return;
            if (latest == null) await RefreshAsync();
            if (latest != null && latest.LauncherUpdateAvailable && latest.ManifestOk)
            {
                await RunLauncherSelfUpdateAsync(discordLogin);
                return;
            }
            if (latest != null && latest.UpdateAvailable && latest.ManifestOk)
            {
                await RunInstallAsync(!string.IsNullOrEmpty(sessionCookie), discordLogin);
                return;
            }
            if (string.IsNullOrEmpty(sessionCookie))
            {
                SetAuthNotice("Please sign in to launch QUB3.", Gold);
                if (authUserBox != null) authUserBox.Focus();
                return;
            }
            LaunchGame(discordLogin);
        }

        async Task RunLauncherSelfUpdateAsync(bool discordLogin)
        {
            SetBusy(true);
            busyCts = new CancellationTokenSource();
            statusLbl.ForeColor = Cyan;
            progressFill.BackColor = Magenta;
            try
            {
                await LauncherCore.DownloadAndSelfUpdateLauncherAsync(
                    serverUrl,
                    baseDir,
                    latest,
                    (pct, msg) => SetProgress(pct, msg),
                    busyCts.Token,
                    discordLogin);
                Application.Exit();
            }
            catch (Exception ex)
            {
                statusLbl.ForeColor = Danger;
                SetProgress(0, "Launcher update failed: " + ex.Message);
            }
            finally
            {
                busyCts = null;
                SetBusy(false);
            }
        }

        async Task OnForceRepairAsync()
        {
            if (busy) return;
            if (latest == null || !latest.ManifestOk) await RefreshAsync();
            if (latest == null || !latest.ManifestOk)
            {
                statusLbl.ForeColor = Danger;
                statusLbl.Text = "Cannot repair: update server manifest is unavailable.";
                return;
            }
            await RunInstallAsync(false);
        }

        async Task RunInstallAsync(bool launchAfter, bool discordLogin = false)
        {
            SetBusy(true);
            busyCts = new CancellationTokenSource();
            statusLbl.ForeColor = Cyan;
            progressFill.BackColor = Cyan;
            try
            {
                await LauncherCore.DownloadAndInstallAsync(
                    serverUrl,
                    baseDir,
                    latest,
                    (pct, msg) => SetProgress(pct, msg),
                    busyCts.Token);
                latest = await LauncherCore.CheckRemoteAsync(serverUrl, baseDir);
                UpdateUiFromCheck(latest);
                if (launchAfter) LaunchGame(discordLogin);
            }
            catch (Exception ex)
            {
                statusLbl.ForeColor = Danger;
                SetProgress(0, "Update failed: " + ex.Message);
            }
            finally
            {
                busyCts = null;
                SetBusy(false);
            }
        }

        static string JsonString(string json, string key)
        {
            var m = Regex.Match(json ?? "", "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }
        static bool JsonBool(string json, string key)
        {
            var m = Regex.Match(json ?? "", "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)");
            return m.Success && m.Groups[1].Value == "true";
        }
        static string JsonEscape(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "");
        }

        async Task SubmitCredentialsAsync()
        {
            if (authState == AuthState.Busy) return;
            string user = (authUserBox.Text ?? "").Trim();
            string pass = authPassBox.Text ?? "";
            string callsign = (authCallsignBox.Text ?? "").Trim();
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pass))
            {
                SetAuthNotice("Enter your username and password.", Danger);
                return;
            }
            authState = AuthState.Busy;
            SetAuthNotice(authSignupMode ? "Creating account…" : "Signing in…", Cyan);
            UpdateAccountUi();
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                {
                    string path = authSignupMode ? "api/account/signup" : "api/account/login";
                    string body = authSignupMode
                        ? "{\"user\":\"" + JsonEscape(user) + "\",\"pass\":\"" + JsonEscape(pass) + "\",\"name\":\"" + JsonEscape(string.IsNullOrEmpty(callsign) ? user : callsign) + "\"}"
                        : "{\"user\":\"" + JsonEscape(user) + "\",\"pass\":\"" + JsonEscape(pass) + "\"}";
                    var resp = await http.PostAsync(serverUrl + path, new StringContent(body, Encoding.UTF8, "application/json"));
                    string json = await resp.Content.ReadAsStringAsync();
                    if (!resp.IsSuccessStatusCode)
                    {
                        SetAuthNotice(JsonString(json, "error") ?? ("Sign-in failed (" + (int)resp.StatusCode + ")."), Danger);
                        authState = AuthState.SignedOut;
                        UpdateAccountUi();
                        return;
                    }
                    string sid = ExtractSessionCookie(resp);
                    if (string.IsNullOrEmpty(sid))
                    {
                        SetAuthNotice("Server did not return a session.", Danger);
                        authState = AuthState.SignedOut;
                        UpdateAccountUi();
                        return;
                    }
                    sessionCookie = sid;
                    signedInUser = JsonString(json, "user") ?? user;
                    signedInDiscordLinked = JsonBool(json, "discord");
                    authPassBox.Text = "";

                    // If user already approved Discord moments ago before logging in, auto-link it right now in the same step!
                    if (!signedInDiscordLinked && !string.IsNullOrEmpty(pendingDiscordProof) && DateTime.UtcNow < pendingDiscordUntil)
                    {
                        try
                        {
                            var linkReq = new HttpRequestMessage(HttpMethod.Post, Program.DefaultServer + "api/account/discord");
                            linkReq.Headers.Add("Cookie", "qub3_sess=" + sessionCookie);
                            linkReq.Content = new StringContent("{\"proof\":\"" + JsonEscape(pendingDiscordProof) + "\",\"action\":\"link\"}", Encoding.UTF8, "application/json");
                            var linkResp = await http.SendAsync(linkReq);
                            if (linkResp.IsSuccessStatusCode)
                            {
                                string newSid = ExtractSessionCookie(linkResp);
                                if (!string.IsNullOrEmpty(newSid)) sessionCookie = newSid;
                                signedInDiscordLinked = true;
                            }
                        }
                        catch { }
                        pendingDiscordProof = null;
                        pendingDiscordHandle = null;
                    }

                    if (authRememberChk.Checked) SaveSessionCookie(sessionCookie); else ClearSavedSessionCookie();
                    authState = AuthState.SignedIn;
                    statusLbl.ForeColor = Mint;
                    statusLbl.Text = signedInDiscordLinked
                        ? "✓ Signed in as " + signedInUser + " (Discord linked) — ready to play!"
                        : "✓ Welcome back, " + signedInUser + " — ready to play!";
                    UpdateAccountUi();
                }
            }
            catch (Exception ex)
            {
                SetAuthNotice("Sign-in error: " + ex.Message, Danger);
                authState = AuthState.SignedOut;
                UpdateAccountUi();
            }
        }

        async Task OnDiscordSignInAsync()
        {
            if (!DiscordAvailable || authState == AuthState.Busy || discordCts != null) return;
            const int port = 43821;
            const string clientId = "1582802308234743961";
            const string redirectUri = "http://127.0.0.1:43821/discord/callback";
            var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            discordCts = cts;
            authState = AuthState.Busy;
            SetAuthNotice("Approve QUB3 in your browser…", Cyan);
            statusLbl.ForeColor = Cyan;
            statusLbl.Text = "Waiting for Discord approval in your browser…";
            UpdateAccountUi();
            TcpListener listener = null;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, port);
                listener.ExclusiveAddressUse = true;
                listener.Start(8);

                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                {
                    var startResp = await http.PostAsync(Program.DefaultServer + "api/account/discord/start",
                        new StringContent("{}", Encoding.UTF8, "application/json"), cts.Token);
                    if (!startResp.IsSuccessStatusCode)
                        throw new Exception("Discord sign-in unavailable (" + (int)startResp.StatusCode + ").");
                    string startJson = await startResp.Content.ReadAsStringAsync();
                    string ticket = JsonString(startJson, "ticket");
                    string state = JsonString(startJson, "state");
                    string challenge = JsonString(startJson, "challenge");
                    if (string.IsNullOrEmpty(ticket) || string.IsNullOrEmpty(state) || string.IsNullOrEmpty(challenge))
                        throw new Exception("Invalid Discord start response.");

                    string authUrl = "https://discord.com/oauth2/authorize?response_type=code&client_id=" + clientId
                        + "&redirect_uri=" + Uri.EscapeDataString(redirectUri)
                        + "&scope=identify&prompt=consent&code_challenge_method=S256&code_challenge=" + challenge
                        + "&state=" + state;
                    Process.Start(new ProcessStartInfo { FileName = authUrl, UseShellExecute = true });

                    string code = null;
                    using (cts.Token.Register(() => { try { listener.Stop(); } catch { } }))
                    {
                        while (code == null && !cts.Token.IsCancellationRequested)
                        {
                            TcpClient client = await listener.AcceptTcpClientAsync();
                            using (client)
                            {
                                client.ReceiveTimeout = 3000;
                                client.SendTimeout = 3000;
                                var stream = client.GetStream();
                                byte[] buf = new byte[8192];
                                int used = 0;
                                while (used < buf.Length)
                                {
                                    int n = await stream.ReadAsync(buf, used, buf.Length - used, cts.Token);
                                    if (n <= 0) break;
                                    used += n;
                                    string raw = Encoding.ASCII.GetString(buf, 0, used);
                                    int end = raw.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                                    if (end < 0) continue;
                                    string firstLine = raw.Substring(0, raw.IndexOf("\r\n", StringComparison.Ordinal));
                                    string[] req = firstLine.Split(' ');
                                    string msg = "Invalid QUB3 request.";
                                    string status = "400 Bad Request";
                                    if (req.Length >= 2 && req[0] == "GET" && req[1].StartsWith("/discord/callback?", StringComparison.Ordinal))
                                    {
                                        var q = new Dictionary<string, string>(StringComparer.Ordinal);
                                        foreach (string pair in req[1].Substring("/discord/callback?".Length).Split('&'))
                                        {
                                            string[] kv = pair.Split(new[] { '=' }, 2);
                                            if (kv.Length == 2) q[kv[0]] = Uri.UnescapeDataString(kv[1]);
                                        }
                                        if (q.ContainsKey("state") && q["state"] == state)
                                        {
                                            status = "200 OK";
                                            if (q.ContainsKey("error"))
                                            {
                                                msg = "Discord sign-in cancelled. You can close this tab.";
                                                code = "";
                                            }
                                            else if (q.ContainsKey("code"))
                                            {
                                                msg = "✓ Discord approved! You can close this tab and return to QUB3 Launcher.";
                                                code = q["code"];
                                            }
                                        }
                                    }
                                    string html = "<!doctype html><html lang=en><meta charset=utf-8><title>QUB3</title>"
                                        + "<style>body{background:#0a1221;color:#e5faff;font:18px system-ui;padding:12vh 9vw}"
                                        + "h1{color:#35e8a2;letter-spacing:.08em}</style><h1>QUB3</h1><p>" + msg + "</p></html>";
                                    byte[] reply = Encoding.UTF8.GetBytes("HTTP/1.1 " + status
                                        + "\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store"
                                        + "\r\nConnection: close\r\nContent-Length: " + Encoding.UTF8.GetByteCount(html) + "\r\n\r\n" + html);
                                    await stream.WriteAsync(reply, 0, reply.Length, cts.Token);
                                    break;
                                }
                            }
                        }
                    }
                    try { listener.Stop(); } catch { }
                    BringLauncherToFront();
                    if (string.IsNullOrEmpty(code))
                        throw new OperationCanceledException("Discord sign-in cancelled.");

                    string finishBody = "{\"ticket\":\"" + JsonEscape(ticket) + "\",\"state\":\"" + JsonEscape(state) + "\",\"code\":\"" + JsonEscape(code) + "\"}";
                    var finishResp = await http.PostAsync(Program.DefaultServer + "api/account/discord/finish",
                        new StringContent(finishBody, Encoding.UTF8, "application/json"), cts.Token);
                    if (!finishResp.IsSuccessStatusCode)
                        throw new Exception("Could not verify Discord approval (" + (int)finishResp.StatusCode + ").");
                    string finishJson = await finishResp.Content.ReadAsStringAsync();
                    string handle = JsonString(finishJson, "handle") ?? "pilot";
                    string proof = JsonString(finishJson, "proof");
                    bool linked = JsonBool(finishJson, "linked");
                    if (string.IsNullOrEmpty(proof))
                        throw new Exception("Invalid Discord approval response.");

                    if (!linked)
                    {
                        if (!string.IsNullOrEmpty(sessionCookie))
                        {
                            // Already signed in: 1-click link directly to the active QUB3 account!
                            var linkReq = new HttpRequestMessage(HttpMethod.Post, Program.DefaultServer + "api/account/discord");
                            linkReq.Headers.Add("Cookie", "qub3_sess=" + sessionCookie);
                            linkReq.Content = new StringContent("{\"proof\":\"" + JsonEscape(proof) + "\",\"action\":\"link\"}", Encoding.UTF8, "application/json");
                            var linkResp = await http.SendAsync(linkReq, cts.Token);
                            string linkJson = await linkResp.Content.ReadAsStringAsync();
                            if (!linkResp.IsSuccessStatusCode)
                                throw new Exception(JsonString(linkJson, "error") ?? "Could not link Discord.");
                            string newSid = ExtractSessionCookie(linkResp);
                            if (!string.IsNullOrEmpty(newSid)) { sessionCookie = newSid; SaveSessionCookie(newSid); }
                            signedInDiscordLinked = true;
                            authState = AuthState.SignedIn;
                            statusLbl.ForeColor = Mint;
                            statusLbl.Text = "✓ Success! Discord @" + handle + " is now linked to " + signedInUser + ".";
                            return;
                        }
                        // Signed out + unlinked Discord: hold proof for 3 min and guide user to log in once right below!
                        pendingDiscordProof = proof;
                        pendingDiscordHandle = handle;
                        pendingDiscordUntil = DateTime.UtcNow.AddSeconds(165);
                        authState = AuthState.SignedOut;
                        SetAuthNotice("✓ Discord @" + handle + " verified! Log in below (or Create Account) to link it automatically.", Gold);
                        statusLbl.ForeColor = Gold;
                        statusLbl.Text = "Discord @" + handle + " verified — log in on the right to finish linking.";
                        if (authUserBox != null) authUserBox.Focus();
                        return;
                    }

                    // Already-linked Discord account: sign straight into QUB3!
                    var loginResp = await http.PostAsync(Program.DefaultServer + "api/account/discord",
                        new StringContent("{\"proof\":\"" + JsonEscape(proof) + "\",\"action\":\"login\"}", Encoding.UTF8, "application/json"), cts.Token);
                    string loginJson = await loginResp.Content.ReadAsStringAsync();
                    if (!loginResp.IsSuccessStatusCode)
                        throw new Exception(JsonString(loginJson, "error") ?? "Could not complete Discord sign-in.");
                    string sid2 = ExtractSessionCookie(loginResp);
                    if (string.IsNullOrEmpty(sid2))
                        throw new Exception("Missing QUB3 session cookie.");
                    sessionCookie = sid2;
                    signedInUser = JsonString(loginJson, "user") ?? handle;
                    signedInDiscordLinked = true;
                    if (authRememberChk == null || authRememberChk.Checked) SaveSessionCookie(sid2);
                    authState = AuthState.SignedIn;
                    statusLbl.ForeColor = Mint;
                    statusLbl.Text = "✓ Signed in as " + signedInUser + " (@" + handle + ") — ready to play!";
                }
            }
            catch (OperationCanceledException)
            {
                SetAuthNotice("Discord sign-in cancelled.", InkDim);
                statusLbl.ForeColor = InkDim;
                statusLbl.Text = "Discord sign-in cancelled.";
            }
            catch (Exception ex)
            {
                SetAuthNotice("Discord failed: " + ex.Message, Danger);
                statusLbl.ForeColor = Danger;
                statusLbl.Text = "Discord sign-in failed: " + ex.Message;
            }
            finally
            {
                try { if (listener != null) listener.Stop(); } catch { }
                if (discordCts == cts) discordCts = null;
                cts.Dispose();
                authState = !string.IsNullOrEmpty(sessionCookie) ? AuthState.SignedIn : AuthState.SignedOut;
                UpdateAccountUi();
            }
        }

        bool PromptLinkAccount(string handle, out string user, out string pass)
        {
            user = null; pass = null;
            using (var dlg = new Form())
            {
                dlg.Text = "Link Discord @" + handle;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(360, 195);
                dlg.MaximizeBox = false; dlg.MinimizeBox = false;
                dlg.BackColor = Bg; dlg.ForeColor = Ink;
                var info = new Label { Text = "Link Discord @" + handle + " to your QUB3 account:", Location = new Point(16, 14), Size = new Size(328, 22), ForeColor = Cyan };
                var uLbl = new Label { Text = "QUB3 Username", Location = new Point(16, 44), Size = new Size(328, 18), ForeColor = InkDim };
                var uBox = new TextBox { Location = new Point(16, 64), Size = new Size(328, 24), BackColor = Bg, ForeColor = Ink };
                var pLbl = new Label { Text = "QUB3 Password", Location = new Point(16, 94), Size = new Size(328, 18), ForeColor = InkDim };
                var pBox = new TextBox { Location = new Point(16, 114), Size = new Size(328, 24), BackColor = Bg, ForeColor = Ink, UseSystemPasswordChar = true };
                var okBtn = new Button { Text = "Link Account", DialogResult = DialogResult.OK, Location = new Point(156, 152), Size = new Size(100, 30), BackColor = Mint, ForeColor = Color.FromArgb(10, 18, 24), FlatStyle = FlatStyle.Flat };
                var cancelBtn = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(264, 152), Size = new Size(80, 30), BackColor = Bg, ForeColor = Ink, FlatStyle = FlatStyle.Flat };
                dlg.Controls.AddRange(new Control[] { info, uLbl, uBox, pLbl, pBox, okBtn, cancelBtn });
                dlg.AcceptButton = okBtn; dlg.CancelButton = cancelBtn;
                if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                user = uBox.Text.Trim(); pass = pBox.Text;
                return !string.IsNullOrEmpty(user) && !string.IsNullOrEmpty(pass);
            }
        }

        void LaunchGame(bool discordLogin)
        {
            string exe = LauncherCore.GameExe(baseDir);
            if (!File.Exists(exe))
            {
                statusLbl.ForeColor = Danger;
                statusLbl.Text = "Missing " + exe + ". Click Repair.";
                return;
            }
            try
            {
                bool hasSession = !string.IsNullOrEmpty(sessionCookie);
                bool hasProof = !hasSession && !string.IsNullOrEmpty(pendingDiscordProof) && DateTime.UtcNow < pendingDiscordUntil;
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    WorkingDirectory = Path.GetDirectoryName(exe),
                    Arguments = (hasSession || discordLogin || hasProof)
                        ? ("--native-server " + (customServer ? serverUrl : Program.DefaultServer) + (hasSession || hasProof ? "" : " --discord-login"))
                        : customServer ? ("--native-server " + serverUrl) : "",
                    UseShellExecute = !(hasSession || hasProof)
                };
                if (hasSession)
                {
                    psi.EnvironmentVariables["QUB3_SESSION_COOKIE"] = sessionCookie;
                }
                else if (hasProof)
                {
                    psi.EnvironmentVariables["QUB3_DISCORD_PROOF"] = pendingDiscordProof;
                    psi.EnvironmentVariables["QUB3_DISCORD_HANDLE"] = pendingDiscordHandle ?? "discord";
                    pendingDiscordProof = null;
                }
                Process.Start(psi);
                statusLbl.ForeColor = Mint;
                statusLbl.Text = "Launched QUB3. Fly safe!";
            }
            catch (Exception ex)
            {
                statusLbl.ForeColor = Danger;
                statusLbl.Text = "Could not start QUB3: " + ex.Message;
            }
        }

        void OnCreateShortcut()
        {
            try
            {
                LauncherCore.CreateDesktopShortcut(baseDir);
                statusLbl.ForeColor = Mint;
                statusLbl.Text = "Created Desktop shortcut (QUB3.lnk) with floating cube icon.";
            }
            catch (Exception ex)
            {
                statusLbl.ForeColor = Danger;
                statusLbl.Text = "Shortcut failed: " + ex.Message;
            }
        }
    }
}
