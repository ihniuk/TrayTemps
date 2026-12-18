using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TrayTemps
{
    public sealed class TrayAppContext : ApplicationContext
    {
        private readonly SensorService _sensors;
        private readonly AppSettings _settings;
        private readonly FlyoutForm _flyout;
        private readonly Timer _pollTimer;
        private readonly Timer _updateTimer;
        private readonly ContextMenuStrip _menu;

        private readonly NotifyIcon _primaryIcon;
        private readonly NotifyIcon _gpuIcon; // Only shown when TrayStyle == DualIcons

        private ToolStripMenuItem _miFanMax;
        private ToolStripMenuItem _miStacked;
        private ToolStripMenuItem _miDual;
        private ToolStripMenuItem _miRate1s;
        private ToolStripMenuItem _miRate2s;
        private ToolStripMenuItem _miRate5s;
        private ToolStripMenuItem _miStartup;
        private ToolStripMenuItem _miAutoUpdate;
        private ToolStripMenuItem _miRunAdmin;
        private ToolStripMenuItem _miInstallPawnIo;

        private bool _isPolling;
        private bool _isCheckingUpdate;
        private bool _isInstallingPawnIo;
        private ThermalSnapshot _latestSnapshot;
        private UpdateInfo _pendingUpdate;

        public TrayAppContext()
        {
            _settings = SettingsManager.Load();
            _sensors = new SensorService();
            _flyout = new FlyoutForm();
            _flyout.RequestInstallPawnIo += InstallPawnIoDriver;
            _flyout.RequestRestartAsAdmin += RestartAsAdministrator;
            _flyout.RequestToggleFanMax += ToggleFanMax;
            _flyout.RequestApplyUpdate += ApplyPendingUpdate;

            SystemEvents.SessionEnding += OnSessionEnding;

            _menu = BuildContextMenu();

            _primaryIcon = new NotifyIcon
            {
                Visible = true,
                Text = "TrayTemps — Loading...",
                ContextMenuStrip = _menu
            };
            _primaryIcon.MouseUp += OnTrayIconMouseUp;

            _gpuIcon = new NotifyIcon
            {
                Visible = _settings.TrayStyle == TrayStyle.DualIcons,
                Text = "TrayTemps GPU — Loading...",
                ContextMenuStrip = _menu
            };
            _gpuIcon.MouseUp += OnTrayIconMouseUp;

            // Render initial placeholder icon right away so tray icon is immediately visible
            SetIconSafely(_primaryIcon, TrayIconRenderer.CreateStackedIcon(null, null));
            if (_gpuIcon.Visible)
                SetIconSafely(_gpuIcon, TrayIconRenderer.CreateSingleSensorIcon(null, true));

            _pollTimer = new Timer { Interval = _settings.RefreshIntervalMs };
            _pollTimer.Tick += (s, e) => PollSensorsAsync();
            _pollTimer.Start();

            // Background update checker: initial check 15s after launch, then every 6 hours
            _updateTimer = new Timer { Interval = 15000 };
            _updateTimer.Tick += (s, e) =>
            {
                _updateTimer.Interval = 6 * 60 * 60 * 1000;
                if (_settings.AutoUpdate)
                    CheckForUpdatesAsync(false);
            };
            _updateTimer.Start();

            // Immediate first read
            PollSensorsAsync();
        }

        private ContextMenuStrip BuildContextMenu()
        {
            var menu = new ContextMenuStrip();

            var miShow = new ToolStripMenuItem("Show Temperatures");
            miShow.Font = new Font(miShow.Font, FontStyle.Bold);
            miShow.Click += (s, e) => ShowFlyout();
            menu.Items.Add(miShow);

            if (_sensors.IsThinkPad)
            {
                _miFanMax = new ToolStripMenuItem("Fan Max (Full Speed)");
                _miFanMax.Click += (s, e) => ToggleFanMax();
                menu.Items.Add(_miFanMax);
            }

            menu.Items.Add(new ToolStripSeparator());

            var miStyle = new ToolStripMenuItem("Tray Style");
            _miStacked = new ToolStripMenuItem("Single Stacked Icon (CPU / GPU)");
            _miDual = new ToolStripMenuItem("Two Separate Icons (CPU + GPU)");
            _miStacked.Click += (s, e) => SetTrayStyle(TrayStyle.StackedSingle);
            _miDual.Click += (s, e) => SetTrayStyle(TrayStyle.DualIcons);
            miStyle.DropDownItems.Add(_miStacked);
            miStyle.DropDownItems.Add(_miDual);
            menu.Items.Add(miStyle);

            var miRate = new ToolStripMenuItem("Refresh Rate");
            _miRate1s = new ToolStripMenuItem("1 second");
            _miRate2s = new ToolStripMenuItem("2 seconds");
            _miRate5s = new ToolStripMenuItem("5 seconds");
            _miRate1s.Click += (s, e) => SetRefreshRate(1000);
            _miRate2s.Click += (s, e) => SetRefreshRate(2000);
            _miRate5s.Click += (s, e) => SetRefreshRate(5000);
            miRate.DropDownItems.Add(_miRate1s);
            miRate.DropDownItems.Add(_miRate2s);
            miRate.DropDownItems.Add(_miRate5s);
            menu.Items.Add(miRate);

            _miStartup = new ToolStripMenuItem("Start with Windows");
            _miStartup.Click += (s, e) => ToggleStartup();
            menu.Items.Add(_miStartup);

            _miAutoUpdate = new ToolStripMenuItem("Auto-update");
            _miAutoUpdate.Click += (s, e) => ToggleAutoUpdate();
            menu.Items.Add(_miAutoUpdate);

            var miCheckUpdates = new ToolStripMenuItem("Check for Updates... (v" + AppInfo.Version + ")");
            miCheckUpdates.Click += (s, e) => CheckForUpdatesAsync(true);
            menu.Items.Add(miCheckUpdates);

            menu.Items.Add(new ToolStripSeparator());

            _miInstallPawnIo = new ToolStripMenuItem("Install PawnIO Driver (Full Sensors)");
            _miInstallPawnIo.Click += (s, e) => InstallPawnIoDriver();
            menu.Items.Add(_miInstallPawnIo);

            _miRunAdmin = new ToolStripMenuItem("Restart as Administrator");
            _miRunAdmin.Click += (s, e) => RestartAsAdministrator();
            menu.Items.Add(_miRunAdmin);

            menu.Items.Add(new ToolStripSeparator());

            var miExit = new ToolStripMenuItem("Exit");
            miExit.Click += (s, e) => ExitThread();
            menu.Items.Add(miExit);

            menu.Opening += (s, e) => SyncMenuChecks();
            SyncMenuChecks();
            return menu;
        }

        private void SyncMenuChecks()
        {
            _miStacked.Checked = _settings.TrayStyle == TrayStyle.StackedSingle;
            _miDual.Checked = _settings.TrayStyle == TrayStyle.DualIcons;
            if (_miFanMax != null)
                _miFanMax.Checked = _sensors.IsFanMaxEnabled;
            _miRate1s.Checked = _settings.RefreshIntervalMs == 1000;
            _miRate2s.Checked = _settings.RefreshIntervalMs == 2000;
            _miRate5s.Checked = _settings.RefreshIntervalMs == 5000;
            _miStartup.Checked = SettingsManager.IsStartupEnabled();
            _miAutoUpdate.Checked = _settings.AutoUpdate;

            bool hasPawnIo = _latestSnapshot != null ? _latestSnapshot.IsPawnIoInstalled : SensorService.CheckPawnIoInstalled();
            _miInstallPawnIo.Visible = !hasPawnIo;
            _miRunAdmin.Visible = !_sensors.IsAdmin;
        }

        private void SetTrayStyle(TrayStyle style)
        {
            if (_settings.TrayStyle == style) return;
            _settings.TrayStyle = style;
            SettingsManager.Save(_settings);
            _gpuIcon.Visible = (style == TrayStyle.DualIcons);
            if (_latestSnapshot != null)
                ApplySnapshotToTray(_latestSnapshot);
        }

        private void SetRefreshRate(int intervalMs)
        {
            _settings.RefreshIntervalMs = intervalMs;
            SettingsManager.Save(_settings);
            _pollTimer.Interval = intervalMs;
        }

        private void ToggleStartup()
        {
            bool currentlyEnabled = SettingsManager.IsStartupEnabled();
            bool ok = SettingsManager.SetStartupEnabled(!currentlyEnabled, Application.ExecutablePath, _sensors.IsAdmin);
            if (!ok)
            {
                MessageBox.Show(
                    "Could not update Windows startup setting.",
                    "TrayTemps",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private void OnTrayIconMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;

            if (_flyout.Visible)
            {
                _flyout.Hide();
            }
            else if (!_flyout.WasJustHidden)
            {
                ShowFlyout();
            }
        }

        private void ShowFlyout()
        {
            if (_latestSnapshot != null)
                _flyout.UpdateSnapshot(_latestSnapshot);
            _flyout.ShowNearTray();
        }

        private async void PollSensorsAsync()
        {
            if (_isPolling) return;
            _isPolling = true;
            try
            {
                ThermalSnapshot snapshot = await Task.Run(() => _sensors.ReadSnapshot());
                _latestSnapshot = snapshot;
                ApplySnapshotToTray(snapshot);
                _flyout.UpdateSnapshot(snapshot);
            }
            catch
            {
                // Ignore transient sensor poll failures.
            }
            finally
            {
                _isPolling = false;
            }
        }

        private void ApplySnapshotToTray(ThermalSnapshot s)
        {
            string cpuStr = s.CpuTempC.HasValue ? string.Format("{0:0}°C", s.CpuTempC.Value) : "N/A";
            string gpuStr = s.PrimaryGpuTempC.HasValue ? string.Format("{0:0}°C", s.PrimaryGpuTempC.Value) : "N/A";
            string fanSuffix = (s.Fan != null && s.Fan.IsMaxEnabled) ? "  [FAN MAX]" : "";

            if (_settings.TrayStyle == TrayStyle.StackedSingle)
            {
                _gpuIcon.Visible = false;
                SetIconSafely(_primaryIcon, TrayIconRenderer.CreateStackedIcon(s.CpuTempC, s.PrimaryGpuTempC));
                _primaryIcon.Text = TruncateTooltip(string.Format("CPU: {0}  |  GPU: {1}{2}", cpuStr, gpuStr, fanSuffix));
            }
            else
            {
                _gpuIcon.Visible = true;
                SetIconSafely(_primaryIcon, TrayIconRenderer.CreateSingleSensorIcon(s.CpuTempC, false));
                _primaryIcon.Text = TruncateTooltip("CPU: " + cpuStr + fanSuffix);

                SetIconSafely(_gpuIcon, TrayIconRenderer.CreateSingleSensorIcon(s.PrimaryGpuTempC, true));
                _gpuIcon.Text = TruncateTooltip("GPU: " + gpuStr);
            }
        }

        private void ToggleFanMax()
        {
            bool target = !_sensors.IsFanMaxEnabled;
            string error;
            if (_sensors.SetFanMax(target, out error))
            {
                PollSensorsAsync();
                return;
            }

            if (!SensorService.CheckPawnIoInstalled())
            {
                DialogResult res = MessageBox.Show(
                    "Fan Max uses the signed PawnIO driver to control your ThinkPad's dual fans.\n\nInstall PawnIO now?",
                    "TrayTemps — Fan Max",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (res == DialogResult.Yes)
                    InstallPawnIoDriver();
            }
            else if (!_sensors.IsAdmin)
            {
                DialogResult res = MessageBox.Show(
                    "Fan Max requires Administrator privileges to communicate with your ThinkPad's fan controller.\n\nRestart TrayTemps as Administrator now?",
                    "TrayTemps — Fan Max",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (res == DialogResult.Yes)
                    RestartAsAdministrator();
            }
            else if (!string.IsNullOrEmpty(error))
            {
                MessageBox.Show(error, "TrayTemps — Fan Max", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            try
            {
                string ignored;
                if (_sensors.IsFanMaxEnabled)
                    _sensors.SetFanMax(false, out ignored);
            }
            catch
            {
            }
        }

        private static void SetIconSafely(NotifyIcon trayIcon, Icon newIcon)
        {
            Icon oldIcon = trayIcon.Icon;
            trayIcon.Icon = newIcon;
            if (oldIcon != null)
                oldIcon.Dispose();
        }

        private static string TruncateTooltip(string text)
        {
            // NotifyIcon.Text limit is 63 chars on older WinForms versions
            if (string.IsNullOrEmpty(text)) return "TrayTemps";
            return text.Length > 63 ? text.Substring(0, 63) : text;
        }

        private void ToggleAutoUpdate()
        {
            _settings.AutoUpdate = !_settings.AutoUpdate;
            SettingsManager.Save(_settings);
            if (_settings.AutoUpdate)
                CheckForUpdatesAsync(false);
        }

        private async void CheckForUpdatesAsync(bool manual)
        {
            if (_isCheckingUpdate) return;
            _isCheckingUpdate = true;
            try
            {
                UpdateInfo update = await UpdateService.CheckForUpdateAsync();
                if (update == null)
                {
                    if (manual)
                    {
                        MessageBox.Show(
                            "TrayTemps v" + AppInfo.Version + " is up to date.",
                            "TrayTemps Updates",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    return;
                }

                _pendingUpdate = update;
                _flyout.SetAvailableUpdate(update);

                // When Auto-update is enabled and we already have Admin privileges, update silently with zero prompts
                if (!manual && _settings.AutoUpdate && _sensors.IsAdmin)
                {
                    bool started = await UpdateService.DownloadAndApplyUpdateAsync(update, true);
                    if (started)
                        ExitThread();
                    return;
                }

                if (manual)
                {
                    DialogResult res = MessageBox.Show(
                        "TrayTemps " + update.TagName + " is available (you have v" + AppInfo.Version + ").\n\nDownload and install the update now?",
                        "TrayTemps Update Available",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Information);
                    if (res == DialogResult.Yes)
                        ApplyPendingUpdate();
                }
            }
            finally
            {
                _isCheckingUpdate = false;
            }
        }

        private async void ApplyPendingUpdate()
        {
            if (_pendingUpdate == null) return;
            bool started = await UpdateService.DownloadAndApplyUpdateAsync(_pendingUpdate, true);
            if (started)
            {
                ExitThread();
            }
            else
            {
                MessageBox.Show(
                    "Could not download or launch the update automatically. Please try again later.",
                    "TrayTemps Update",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private async void InstallPawnIoDriver()
        {
            if (_isInstallingPawnIo) return;
            _isInstallingPawnIo = true;
            try
            {
                string error = null;
                bool ok = await Task.Run(() => UpdateService.DownloadAndInstallPawnIo(out error));
                if (ok)
                {
                    // Restart elevated so LibreHardwareMonitorLib re-initializes PawnIO handles for Ryzen/Intel/RAM/EC
                    RestartAsAdministrator();
                }
                else
                {
                    MessageBox.Show(
                        "PawnIO installation did not complete: " + (error ?? "Unknown error") + "\n\nYou can also download it manually from https://pawnio.eu/",
                        "TrayTemps — PawnIO",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
            finally
            {
                _isInstallingPawnIo = false;
            }
        }

        private void RestartAsAdministrator()
        {
            try
            {
                var psi = new ProcessStartInfo(Application.ExecutablePath, "--elevated")
                {
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process.Start(psi);
                ExitThread();
            }
            catch
            {
                // User cancelled UAC prompt.
            }
        }

        protected override void ExitThreadCore()
        {
            SystemEvents.SessionEnding -= OnSessionEnding;
            _pollTimer.Stop();
            _pollTimer.Dispose();
            _updateTimer.Stop();
            _updateTimer.Dispose();

            _primaryIcon.Visible = false;
            if (_primaryIcon.Icon != null) _primaryIcon.Icon.Dispose();
            _primaryIcon.Dispose();

            _gpuIcon.Visible = false;
            if (_gpuIcon.Icon != null) _gpuIcon.Icon.Dispose();
            _gpuIcon.Dispose();

            _flyout.Dispose();
            _menu.Dispose();
            _sensors.Dispose();

            base.ExitThreadCore();
        }
    }
}
