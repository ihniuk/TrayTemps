using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TrayTempsSetup
{
    internal static class SetupProgram
    {
        public const string AppName = "TrayTemps";
        public const string AppVersion = "1.1.0";
        public const string Publisher = "TrayTemps";
        public const string PawnIoSetupUrl = "https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe";
        public const string UninstallRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TrayTemps";
        public const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string TaskName = "TrayTempsAutoStart";

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool uninstall = false;
            bool silent = false;
            bool update = false;
            if (args != null)
            {
                foreach (string a in args)
                {
                    if (a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase) || a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase))
                        uninstall = true;
                    else if (a.Equals("--silent", StringComparison.OrdinalIgnoreCase) || a.Equals("/S", StringComparison.OrdinalIgnoreCase))
                        silent = true;
                    else if (a.Equals("--update", StringComparison.OrdinalIgnoreCase) || a.Equals("/update", StringComparison.OrdinalIgnoreCase))
                        update = true;
                }
            }

            if (uninstall)
            {
                RunUninstall(silent);
                return;
            }

            if (silent || update)
            {
                string targetDir = InstallerEngine.GetInstalledDirectory();
                bool hasStartMenu = Directory.Exists(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName));
                bool hasDesktop = File.Exists(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "TrayTemps.lnk"));
                bool hasStartup = InstallerEngine.IsStartupConfigured();

                // On silent fresh install, default to Start Menu + Startup + PawnIO; on update, preserve existing choices
                bool createStartMenu = update ? hasStartMenu : true;
                bool startWithWindows = update ? hasStartup : true;
                bool createDesktop = update ? hasDesktop : false;
                bool installPawnIo = !InstallerEngine.IsPawnIoInstalled();

                InstallerEngine.Install(targetDir, createStartMenu, startWithWindows, createDesktop, installPawnIo, true, null);
                return;
            }

            Application.Run(new SetupForm());
        }

        private static void RunUninstall(bool silent)
        {
            if (!silent)
            {
                DialogResult res = MessageBox.Show(
                    "Remove TrayTemps and its startup task from this computer?",
                    "Uninstall TrayTemps",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (res != DialogResult.Yes)
                    return;
            }

            string installDir = InstallerEngine.GetInstalledDirectory();
            InstallerEngine.Uninstall(installDir);

            if (!silent)
            {
                MessageBox.Show(
                    "TrayTemps has been uninstalled.",
                    "Uninstall TrayTemps",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }
    }

    internal static class InstallerEngine
    {
        public static string GetInstalledDirectory()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(SetupProgram.UninstallRegPath, false))
                {
                    if (key != null)
                    {
                        string loc = key.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrWhiteSpace(loc))
                            return loc;
                    }
                }
            }
            catch { }

            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), SetupProgram.AppName);
        }

        public static bool IsStartupConfigured()
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", "/Query /TN \"" + SetupProgram.TaskName + "\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        p.WaitForExit(2000);
                        if (p.ExitCode == 0) return true;
                    }
                }
            }
            catch { }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SetupProgram.RunRegPath, false))
                {
                    if (key != null && key.GetValue(SetupProgram.AppName) != null)
                        return true;
                }
            }
            catch { }

            return false;
        }

        public static bool IsPawnIoInstalled()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO", false))
                {
                    if (key != null) return true;
                }
            }
            catch { }
            return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\PawnIO.sys"));
        }

        public static void Install(
            string installDir,
            bool createStartMenu,
            bool startWithWindows,
            bool createDesktop,
            bool installPawnIo,
            bool launchAfter,
            Action<int, string> progress)
        {
            Report(progress, 10, "Stopping any running TrayTemps instance...");
            StopRunningApp();

            Report(progress, 25, "Extracting application files...");
            Directory.CreateDirectory(installDir);
            ExtractPayload(installDir);

            string exePath = Path.Combine(installDir, "TrayTemps.exe");
            string uninstallerPath = Path.Combine(installDir, "Uninstall.exe");

            Report(progress, 50, "Registering uninstaller...");
            string selfPath = Assembly.GetExecutingAssembly().Location;
            if (!selfPath.Equals(uninstallerPath, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfPath, uninstallerPath, true);
            }
            RegisterUninstallEntry(installDir, exePath, uninstallerPath);

            Report(progress, 65, "Creating shortcuts...");
            if (createStartMenu)
            {
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                    SetupProgram.AppName);
                Directory.CreateDirectory(startMenuDir);
                CreateShortcut(Path.Combine(startMenuDir, "TrayTemps.lnk"), exePath, installDir, "System tray temperature & fan monitor");
                CreateShortcut(Path.Combine(startMenuDir, "Uninstall TrayTemps.lnk"), uninstallerPath, installDir, "Uninstall TrayTemps", "--uninstall");
            }

            if (createDesktop)
            {
                string desktopPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "TrayTemps.lnk");
                CreateShortcut(desktopPath, exePath, installDir, "System tray temperature & fan monitor");
            }

            Report(progress, 75, "Configuring Windows startup...");
            RemoveRunKey();
            if (startWithWindows)
                CreateElevatedStartupTask(exePath);
            else
                RemoveScheduledTask();

            if (installPawnIo && !IsPawnIoInstalled())
            {
                Report(progress, 85, "Downloading & installing PawnIO driver...");
                if (!InstallPawnIoDirect())
                {
                    RunProcess("winget.exe", "install --id namazso.PawnIO --accept-source-agreements --accept-package-agreements --silent", 90000);
                }
            }

            if (launchAfter && File.Exists(exePath))
            {
                Report(progress, 95, "Launching TrayTemps...");
                try
                {
                    var psi = new ProcessStartInfo(exePath)
                    {
                        WorkingDirectory = installDir,
                        UseShellExecute = true
                    };
                    Process.Start(psi);
                }
                catch { }
            }

            Report(progress, 100, "Installation complete.");
        }

        public static void Uninstall(string installDir)
        {
            StopRunningApp();
            RemoveScheduledTask();
            RemoveRunKey();

            // Remove Start Menu folder
            try
            {
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                    SetupProgram.AppName);
                if (Directory.Exists(startMenuDir))
                    Directory.Delete(startMenuDir, true);
            }
            catch { }

            // Remove Desktop shortcut
            try
            {
                string desktopLnk = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "TrayTemps.lnk");
                if (File.Exists(desktopLnk))
                    File.Delete(desktopLnk);
            }
            catch { }

            // Remove Uninstall registry entry
            try
            {
                Registry.LocalMachine.DeleteSubKeyTree(SetupProgram.UninstallRegPath, false);
            }
            catch { }

            // Delete files except currently executing Uninstall.exe, then schedule directory cleanup
            string selfPath = Assembly.GetExecutingAssembly().Location;
            if (Directory.Exists(installDir))
            {
                foreach (string file in Directory.GetFiles(installDir, "*", SearchOption.AllDirectories))
                {
                    if (file.Equals(selfPath, StringComparison.OrdinalIgnoreCase))
                        continue;
                    try { File.Delete(file); } catch { }
                }

                try
                {
                    var psi = new ProcessStartInfo("cmd.exe",
                        string.Format("/c ping 127.0.0.1 -n 3 > nul & rd /s /q \"{0}\"", installDir))
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    Process.Start(psi);
                }
                catch { }
            }
        }

        private static void StopRunningApp()
        {
            foreach (Process p in Process.GetProcessesByName("TrayTemps"))
            {
                try
                {
                    p.Kill();
                    p.WaitForExit(3000);
                }
                catch { }
                finally
                {
                    p.Dispose();
                }
            }
        }

        private static void ExtractPayload(string targetDir)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream("payload.zip"))
            {
                if (stream == null)
                    throw new InvalidOperationException("Embedded payload.zip not found in installer.");

                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name))
                            continue;

                        string destPath = Path.Combine(targetDir, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                        string destDir = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrEmpty(destDir))
                            Directory.CreateDirectory(destDir);

                        using (Stream src = entry.Open())
                        using (FileStream dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            src.CopyTo(dst);
                        }
                    }
                }
            }
        }

        private static void RegisterUninstallEntry(string installDir, string exePath, string uninstallerPath)
        {
            long totalBytes = 0;
            foreach (string f in Directory.GetFiles(installDir, "*", SearchOption.AllDirectories))
            {
                try { totalBytes += new FileInfo(f).Length; } catch { }
            }
            int sizeKb = Math.Max(1, (int)(totalBytes / 1024));

            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(SetupProgram.UninstallRegPath))
            {
                if (key == null) return;
                key.SetValue("DisplayName", SetupProgram.AppName);
                key.SetValue("DisplayVersion", SetupProgram.AppVersion);
                key.SetValue("Publisher", SetupProgram.Publisher);
                key.SetValue("InstallLocation", installDir);
                key.SetValue("DisplayIcon", exePath);
                key.SetValue("UninstallString", "\"" + uninstallerPath + "\" --uninstall");
                key.SetValue("QuietUninstallString", "\"" + uninstallerPath + "\" --uninstall --silent");
                key.SetValue("EstimatedSize", sizeKb, RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string workingDir, string description, string args = "")
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
                if (!string.IsNullOrEmpty(args))
                    scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { args });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath + ",0" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(shell);
            }
            catch { }
        }

        private static void CreateElevatedStartupTask(string exePath)
        {
            string args = string.Format(
                "/Create /F /RL HIGHEST /SC ONLOGON /TN \"{0}\" /TR \"\\\"{1}\\\"\"",
                SetupProgram.TaskName,
                exePath);
            RunProcess("schtasks.exe", args, 5000);
        }

        private static void RemoveScheduledTask()
        {
            RunProcess("schtasks.exe", "/Delete /F /TN \"" + SetupProgram.TaskName + "\"", 4000);
        }

        private static void RemoveRunKey()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SetupProgram.RunRegPath, true))
                {
                    if (key != null && key.GetValue(SetupProgram.AppName) != null)
                        key.DeleteValue(SetupProgram.AppName, false);
                }
            }
            catch { }
        }

        private static bool InstallPawnIoDirect()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                string tempDir = Path.Combine(Path.GetTempPath(), "TrayTemps-PawnIO");
                Directory.CreateDirectory(tempDir);
                string installerPath = Path.Combine(tempDir, "PawnIO_setup.exe");

                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = SetupProgram.AppName + "-Setup/" + SetupProgram.AppVersion;
                    wc.DownloadFile(SetupProgram.PawnIoSetupUrl, installerPath);
                }

                var fi = new FileInfo(installerPath);
                if (!fi.Exists || fi.Length < 50000)
                    return false;

                var psi = new ProcessStartInfo(installerPath, "-install -silent")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        p.WaitForExit(120000);
                        return p.ExitCode == 0 || p.ExitCode == 3010;
                    }
                }
            }
            catch { }
            return false;
        }

        private static void RunProcess(string fileName, string args, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo(fileName, args)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(timeoutMs);
                }
            }
            catch { }
        }

        private static void Report(Action<int, string> progress, int pct, string msg)
        {
            if (progress != null) progress(pct, msg);
        }
    }

    internal sealed class SetupForm : Form
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private static readonly Color BgColor = Color.FromArgb(20, 23, 29);
        private static readonly Color CardColor = Color.FromArgb(29, 34, 43);
        private static readonly Color BorderColor = Color.FromArgb(46, 54, 68);
        private static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
        private static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);
        private static readonly Color AccentBlue = Color.FromArgb(2, 132, 199);

        private readonly TextBox _txtPath;
        private readonly CheckBox _chkStartup;
        private readonly CheckBox _chkStartMenu;
        private readonly CheckBox _chkDesktop;
        private readonly CheckBox _chkPawnIo;
        private readonly CheckBox _chkLaunch;
        private readonly ProgressBar _progress;
        private readonly Label _lblStatus;
        private readonly Button _btnInstall;
        private readonly Button _btnCancel;
        private bool _completed;

        public SetupForm()
        {
            Text = "TrayTemps Setup";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(460, 390);
            BackColor = BgColor;
            ForeColor = TextPrimary;
            Font = new Font("Segoe UI", 9f);

            var lblTitle = new Label
            {
                Text = "TrayTemps",
                Font = new Font("Segoe UI", 16f, FontStyle.Bold),
                ForeColor = TextPrimary,
                Location = new Point(24, 18),
                AutoSize = true
            };
            Controls.Add(lblTitle);

            var lblSub = new Label
            {
                Text = "Discreet system tray thermal & fan monitor  ·  v" + SetupProgram.AppVersion,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextSecondary,
                Location = new Point(25, 48),
                AutoSize = true
            };
            Controls.Add(lblSub);

            var lblDir = new Label
            {
                Text = "Install location:",
                ForeColor = TextSecondary,
                Location = new Point(24, 82),
                AutoSize = true
            };
            Controls.Add(lblDir);

            _txtPath = new TextBox
            {
                Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), SetupProgram.AppName),
                Location = new Point(24, 102),
                Width = 328,
                BackColor = CardColor,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            Controls.Add(_txtPath);

            var btnBrowse = new Button
            {
                Text = "Browse...",
                Location = new Point(360, 100),
                Size = new Size(76, 25),
                FlatStyle = FlatStyle.Flat,
                BackColor = CardColor,
                ForeColor = TextPrimary
            };
            btnBrowse.FlatAppearance.BorderColor = BorderColor;
            btnBrowse.Click += (s, e) =>
            {
                using (var dlg = new FolderBrowserDialog { SelectedPath = _txtPath.Text })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                        _txtPath.Text = dlg.SelectedPath;
                }
            };
            Controls.Add(btnBrowse);

            int y = 142;
            _chkStartup = AddCheck("Start TrayTemps automatically with Windows (no UAC prompt)", true, 24, y); y += 26;
            _chkStartMenu = AddCheck("Create Start Menu shortcut", true, 24, y); y += 26;
            _chkDesktop = AddCheck("Create Desktop shortcut", false, 24, y); y += 26;
            bool hasPawnIo = InstallerEngine.IsPawnIoInstalled();
            _chkPawnIo = AddCheck(
                hasPawnIo ? "PawnIO driver already installed" : "Install PawnIO driver (unlocks core, drive & fan sensors)",
                !hasPawnIo, 24, y);
            if (hasPawnIo)
            {
                _chkPawnIo.Enabled = false;
                _chkPawnIo.ForeColor = TextSecondary;
            }
            y += 26;
            _chkLaunch = AddCheck("Launch TrayTemps after installation", true, 24, y);

            _lblStatus = new Label
            {
                Text = "Ready to install.",
                ForeColor = TextSecondary,
                Location = new Point(24, 286),
                Size = new Size(412, 18)
            };
            Controls.Add(_lblStatus);

            _progress = new ProgressBar
            {
                Location = new Point(24, 308),
                Size = new Size(412, 12),
                Style = ProgressBarStyle.Continuous
            };
            Controls.Add(_progress);

            _btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(268, 340),
                Size = new Size(80, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = CardColor,
                ForeColor = TextPrimary
            };
            _btnCancel.FlatAppearance.BorderColor = BorderColor;
            _btnCancel.Click += (s, e) => Close();
            Controls.Add(_btnCancel);

            _btnInstall = new Button
            {
                Text = "Install",
                Location = new Point(356, 340),
                Size = new Size(80, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = AccentBlue,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            _btnInstall.FlatAppearance.BorderSize = 0;
            _btnInstall.Click += OnInstallClick;
            Controls.Add(_btnInstall);
        }

        private CheckBox AddCheck(string text, bool isChecked, int x, int y)
        {
            var cb = new CheckBox
            {
                Text = text,
                Checked = isChecked,
                Location = new Point(x, y),
                AutoSize = true,
                ForeColor = TextPrimary
            };
            Controls.Add(cb);
            return cb;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                int round = 2;
                DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            }
            catch { }
        }

        private async void OnInstallClick(object sender, EventArgs e)
        {
            if (_completed)
            {
                Close();
                return;
            }

            string dir = _txtPath.Text.Trim();
            if (string.IsNullOrEmpty(dir))
            {
                MessageBox.Show(this, "Please select an installation directory.", "TrayTemps Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _btnInstall.Enabled = false;
            _btnCancel.Enabled = false;
            _txtPath.Enabled = false;
            _chkStartup.Enabled = false;
            _chkStartMenu.Enabled = false;
            _chkDesktop.Enabled = false;
            _chkPawnIo.Enabled = false;
            _chkLaunch.Enabled = false;

            bool startMenu = _chkStartMenu.Checked;
            bool startup = _chkStartup.Checked;
            bool desktop = _chkDesktop.Checked;
            bool pawnIo = _chkPawnIo.Enabled && _chkPawnIo.Checked;
            bool launch = _chkLaunch.Checked;

            try
            {
                await Task.Run(() =>
                {
                    InstallerEngine.Install(dir, startMenu, startup, desktop, pawnIo, launch, (pct, msg) =>
                    {
                        BeginInvoke((Action)(() =>
                        {
                            _progress.Value = Math.Max(0, Math.Min(100, pct));
                            _lblStatus.Text = msg;
                        }));
                    });
                });

                _completed = true;
                _btnInstall.Text = "Finish";
                _btnInstall.Enabled = true;
                _lblStatus.ForeColor = Color.FromArgb(52, 211, 153);
            }
            catch (Exception ex)
            {
                _lblStatus.Text = "Installation failed: " + ex.Message;
                _lblStatus.ForeColor = Color.FromArgb(248, 113, 113);
                _btnCancel.Enabled = true;
                _btnInstall.Enabled = true;
            }
        }
    }
}
