using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace TrayTemps
{
    public sealed class UpdateInfo
    {
        public Version Version { get; set; }
        public string TagName { get; set; }
        public string DownloadUrl { get; set; }
        public string ReleasePageUrl { get; set; }
    }

    public static class UpdateService
    {
        private static readonly Regex TagRegex = new Regex("\"tag_name\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex HtmlUrlRegex = new Regex("\"html_url\"\\s*:\\s*\"(https://github\\.com/[^\"]+/releases/tag/[^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex SetupUrlRegex = new Regex("\"browser_download_url\"\\s*:\\s*\"([^\"]*TrayTemps-Setup\\.exe)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static UpdateService()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch { }
        }

        public static Version CurrentVersion
        {
            get { return ParseVersion(AppInfo.Version); }
        }

        public static Task<UpdateInfo> CheckForUpdateAsync()
        {
            return Task.Run(() => CheckForUpdate());
        }

        public static UpdateInfo CheckForUpdate()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(AppInfo.ReleasesApiUrl);
                req.UserAgent = AppInfo.Name + "/" + AppInfo.Version;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;

                string json;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream())
                using (var reader = new StreamReader(stream))
                {
                    json = reader.ReadToEnd();
                }

                Match tagMatch = TagRegex.Match(json);
                Match setupMatch = SetupUrlRegex.Match(json);
                if (!tagMatch.Success || !setupMatch.Success)
                    return null;

                string tag = tagMatch.Groups[1].Value;
                Version remoteVer = ParseVersion(tag);
                if (remoteVer == null || remoteVer <= CurrentVersion)
                    return null;

                Match pageMatch = HtmlUrlRegex.Match(json);
                return new UpdateInfo
                {
                    Version = remoteVer,
                    TagName = tag,
                    DownloadUrl = setupMatch.Groups[1].Value.Replace("\\/", "/"),
                    ReleasePageUrl = pageMatch.Success ? pageMatch.Groups[1].Value.Replace("\\/", "/") : null
                };
            }
            catch
            {
                return null;
            }
        }

        public static Task<bool> DownloadAndApplyUpdateAsync(UpdateInfo update, bool silent)
        {
            return Task.Run(() => DownloadAndApplyUpdate(update, silent));
        }

        public static bool DownloadAndApplyUpdate(UpdateInfo update, bool silent)
        {
            if (update == null || string.IsNullOrEmpty(update.DownloadUrl))
                return false;

            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                string tempDir = Path.Combine(Path.GetTempPath(), "TrayTemps-Update");
                Directory.CreateDirectory(tempDir);
                string setupPath = Path.Combine(tempDir, "TrayTemps-Setup.exe");

                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = AppInfo.Name + "/" + AppInfo.Version;
                    wc.DownloadFile(update.DownloadUrl, setupPath);
                }

                // Basic sanity check: non-empty PE executable ("MZ" header)
                var fi = new FileInfo(setupPath);
                if (!fi.Exists || fi.Length < 100000)
                    return false;

                byte[] header = new byte[2];
                using (var fs = File.OpenRead(setupPath))
                {
                    if (fs.Read(header, 0, 2) < 2 || header[0] != 'M' || header[1] != 'Z')
                        return false;
                }

                string args = silent ? "--silent --update" : "--update";
                var psi = new ProcessStartInfo(setupPath, args)
                {
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool DownloadAndInstallPawnIo(out string error)
        {
            error = null;
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                string tempDir = Path.Combine(Path.GetTempPath(), "TrayTemps-PawnIO");
                Directory.CreateDirectory(tempDir);
                string installerPath = Path.Combine(tempDir, "PawnIO_setup.exe");

                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = AppInfo.Name + "/" + AppInfo.Version;
                    wc.DownloadFile(AppInfo.PawnIoSetupUrl, installerPath);
                }

                var fi = new FileInfo(installerPath);
                if (!fi.Exists || fi.Length < 50000)
                {
                    error = "Downloaded PawnIO installer appears incomplete.";
                    return false;
                }

                var psi = new ProcessStartInfo(installerPath, "-install -silent")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(psi))
                {
                    if (p == null)
                    {
                        error = "Could not launch PawnIO installer.";
                        return false;
                    }
                    p.WaitForExit(120000);
                    // Exit code 0 = success, 3010 = success (reboot recommended)
                    if (p.ExitCode != 0 && p.ExitCode != 3010)
                    {
                        error = "PawnIO installer exited with code " + p.ExitCode + ".";
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static Version ParseVersion(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash > 0)
                s = s.Substring(0, dash);
            Version v;
            return Version.TryParse(s, out v) ? v : null;
        }
    }
}
