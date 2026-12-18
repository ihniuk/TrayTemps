using System;
using System.IO;
using System.Diagnostics;
using Microsoft.Win32;

namespace TrayTemps
{
    public enum TrayStyle
    {
        StackedSingle = 0,
        DualIcons = 1
    }

    public sealed class AppSettings
    {
        public TrayStyle TrayStyle { get; set; }
        public int RefreshIntervalMs { get; set; }
        public bool AutoUpdate { get; set; }

        public AppSettings()
        {
            TrayStyle = TrayStyle.StackedSingle;
            RefreshIntervalMs = 2000;
            AutoUpdate = true;
        }
    }

    public static class SettingsManager
    {
        private static readonly string SettingsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TrayTemps");
        private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.ini");
        private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppValueName = "TrayTemps";
        private const string TaskName = "TrayTempsAutoStart";

        public static AppSettings Load()
        {
            var settings = new AppSettings();
            try
            {
                if (!File.Exists(SettingsPath))
                    return settings;

                foreach (string rawLine in File.ReadAllLines(SettingsPath))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;

                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();

                    if (key.Equals("TrayStyle", StringComparison.OrdinalIgnoreCase))
                    {
                        int parsed;
                        if (int.TryParse(val, out parsed) && Enum.IsDefined(typeof(TrayStyle), parsed))
                            settings.TrayStyle = (TrayStyle)parsed;
                    }
                    else if (key.Equals("RefreshIntervalMs", StringComparison.OrdinalIgnoreCase))
                    {
                        int parsed;
                        if (int.TryParse(val, out parsed) && parsed >= 500 && parsed <= 30000)
                            settings.RefreshIntervalMs = parsed;
                    }
                    else if (key.Equals("AutoUpdate", StringComparison.OrdinalIgnoreCase))
                    {
                        settings.AutoUpdate = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch
            {
                // Keep defaults on parse error.
            }
            return settings;
        }

        public static void Save(AppSettings settings)
        {
            try
            {
                Directory.CreateDirectory(SettingsDir);
                string content = string.Format(
                    "TrayStyle={0}\r\nRefreshIntervalMs={1}\r\nAutoUpdate={2}\r\n",
                    (int)settings.TrayStyle,
                    settings.RefreshIntervalMs,
                    settings.AutoUpdate ? 1 : 0);
                File.WriteAllText(SettingsPath, content);
            }
            catch
            {
                // Non-fatal.
            }
        }

        public static bool IsStartupEnabled()
        {
            // Check Task Scheduler first (used when elevated for silent admin autostart)
            if (IsScheduledTaskPresent())
                return true;

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue(AppValueName);
                        return val != null && !string.IsNullOrEmpty(val.ToString());
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static bool SetStartupEnabled(bool enable, string exePath, bool isAdmin)
        {
            try
            {
                if (!enable)
                {
                    RemoveScheduledTask();
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true))
                    {
                        if (key != null && key.GetValue(AppValueName) != null)
                            key.DeleteValue(AppValueName, false);
                    }
                    return true;
                }

                // If running as admin, prefer an elevated logon task so it starts silently without UAC prompts.
                if (isAdmin && CreateElevatedStartupTask(exePath))
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true))
                    {
                        if (key != null && key.GetValue(AppValueName) != null)
                            key.DeleteValue(AppValueName, false);
                    }
                    return true;
                }

                // Fallback: standard HKCU Run key (non-elevated).
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true))
                {
                    if (key != null)
                    {
                        key.SetValue(AppValueName, "\"" + exePath + "\"");
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool IsScheduledTaskPresent()
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", "/Query /TN \"" + TaskName + "\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        p.WaitForExit(2000);
                        return p.ExitCode == 0;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool CreateElevatedStartupTask(string exePath)
        {
            try
            {
                string args = string.Format(
                    "/Create /F /RL HIGHEST /SC ONLOGON /TN \"{0}\" /TR \"\\\"{1}\\\"\"",
                    TaskName,
                    exePath);
                var psi = new ProcessStartInfo("schtasks.exe", args)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        p.WaitForExit(3000);
                        return p.ExitCode == 0;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static void RemoveScheduledTask()
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", "/Delete /F /TN \"" + TaskName + "\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(2000);
                }
            }
            catch
            {
            }
        }
    }
}
