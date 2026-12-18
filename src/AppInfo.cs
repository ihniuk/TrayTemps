using System;

namespace TrayTemps
{
    public static class AppInfo
    {
        public const string Name = "TrayTemps";
        public const string Version = "1.2.0";
        public const string GitHubOwner = "ihniuk";
        public const string GitHubRepo = "TrayTemps";
        public const string ReleasesApiUrl = "https://api.github.com/repos/" + GitHubOwner + "/" + GitHubRepo + "/releases/latest";
        public const string ReleasesPageUrl = "https://github.com/" + GitHubOwner + "/" + GitHubRepo + "/releases/latest";
        public const string PawnIoReleasesPageUrl = "https://github.com/namazso/PawnIO.Setup/releases/latest";
    }
}
