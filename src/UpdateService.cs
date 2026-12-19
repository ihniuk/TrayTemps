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
        public string MsiDownloadUrl { get; set; }
        public string ReleasePageUrl { get; set; }
    }

    /// <summary>
    /// Checks GitHub Releases for newer versions of TrayTemps and applies one-click MSI updates
    /// via Windows Installer (msiexec.exe /passive) with Windows Restart Manager relaunch.
    /// </summary>
    public static class UpdateService
    {
        private static readonly Regex TagRegex = new Regex("\"tag_name\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex HtmlUrlRegex = new Regex("\"html_url\"\\s*:\\s*\"(https://github\\.com/[^\"]+/releases/tag/[^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex MsiUrlRegex = new Regex("\"browser_download_url\"\\s*:\\s*\"(https://github\\.com/[^\"]*TrayTemps-Setup\\.msi)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Standard OLE Compound File (MSI) magic bytes: D0 CF 11 E0 A1 B1 1A E1
        private static readonly byte[] MsiHeaderMagic = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };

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
                if (!tagMatch.Success)
                    return null;

                string tag = tagMatch.Groups[1].Value;
                Version remoteVer = ParseVersion(tag);
                if (remoteVer == null || remoteVer <= CurrentVersion)
                    return null;

                Match pageMatch = HtmlUrlRegex.Match(json);
                Match msiMatch = MsiUrlRegex.Match(json);

                return new UpdateInfo
                {
                    Version = remoteVer,
                    TagName = tag,
                    MsiDownloadUrl = msiMatch.Success ? msiMatch.Groups[1].Value.Replace("\\/", "/") : null,
                    ReleasePageUrl = pageMatch.Success
                        ? pageMatch.Groups[1].Value.Replace("\\/", "/")
                        : AppInfo.ReleasesPageUrl
                };
            }
            catch
            {
                return null;
            }
        }

        public static Task<bool> DownloadAndRunMsiUpdateAsync(UpdateInfo update)
        {
            return Task.Run(() => DownloadAndRunMsiUpdate(update));
        }

        public static bool DownloadAndRunMsiUpdate(UpdateInfo update)
        {
            if (update == null || string.IsNullOrEmpty(update.MsiDownloadUrl))
                return false;

            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                string tempDir = Path.Combine(Path.GetTempPath(), "TrayTemps-Update");
                Directory.CreateDirectory(tempDir);
                string msiPath = Path.Combine(tempDir, "TrayTemps-Setup-" + update.TagName + ".msi");

                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = AppInfo.Name + "/" + AppInfo.Version;
                    wc.DownloadFile(update.MsiDownloadUrl, msiPath);
                }

                // Verify MSI file size and OLE Compound File header
                var fi = new FileInfo(msiPath);
                if (!fi.Exists || fi.Length < 100000)
                    return false;

                byte[] header = new byte[MsiHeaderMagic.Length];
                using (var fs = File.OpenRead(msiPath))
                {
                    if (fs.Read(header, 0, header.Length) < header.Length)
                        return false;
                }
                for (int i = 0; i < MsiHeaderMagic.Length; i++)
                {
                    if (header[i] != MsiHeaderMagic[i])
                        return false;
                }

                // Launch standard Windows Installer passive UI (progress bar only, auto-closes & relaunches via Restart Manager)
                string msiExecPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe");
                var psi = new ProcessStartInfo(msiExecPath, string.Format("/i \"{0}\" /passive", msiPath))
                {
                    UseShellExecute = true
                };
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void OpenUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return;
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch { }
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
