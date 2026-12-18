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
        public string ReleasePageUrl { get; set; }
    }

    /// <summary>
    /// Checks GitHub Releases (read-only HTTPS JSON query) for newer versions of TrayTemps
    /// and opens the official GitHub release page in the user's browser when requested.
    /// </summary>
    public static class UpdateService
    {
        private static readonly Regex TagRegex = new Regex("\"tag_name\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex HtmlUrlRegex = new Regex("\"html_url\"\\s*:\\s*\"(https://github\\.com/[^\"]+/releases/tag/[^\"]+)\"", RegexOptions.Compiled);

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
                return new UpdateInfo
                {
                    Version = remoteVer,
                    TagName = tag,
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
