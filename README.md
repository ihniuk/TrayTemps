# TrayTemps

A lightweight, discreet Windows 11 system tray thermal & fan monitor written in C# (.NET Framework 4.7.2) powered by [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) and the signed [PawnIO](https://pawnio.eu/) driver.

## Screenshots

### System Tray Icon
Discreet stacked CPU (blue) and GPU (green) temperature readout in °C directly in the Windows 11 taskbar:

![TrayTemps system tray icon](docs/screenshots/tray-bar.png)

### Thermal & Fan Control Flyout
| AMD Ryzen Desktop (with Taskbar) | Intel Workstation / ThinkPad (Per-Core Temps) |
| :---: | :---: |
| ![AMD Ryzen Desktop Flyout](docs/screenshots/desktop-ryzen-tray.png) | ![Intel ThinkPad Flyout](docs/screenshots/intel-thinkpad-flyout.png) |

## Features
- **Discreet system tray readout (°C):** Displays **CPU** (top, sky-blue accent) and **GPU** (bottom, emerald accent) temperatures in a crisp pixel-aligned icon—or switch to **Two Separate Icons (CPU + GPU)** via right-click → *Tray Style*. Automatically adapts to Windows Light or Dark taskbar themes and shifts to amber (≥72 °C) / red (≥85 °C) under load.
- **Click-to-expand Windows 11 flyout:** Borderless dark-mode popup (no taskbar button or Alt+Tab clutter; click away or press `Esc` to hide) showing:
  - **CPU & GPU summary cards** with live **2-minute background sparkline graphs** and thermal bars
  - **CPU Dies** (AMD Ryzen CCD1/CCD2 temps) & **GPU Details** (Hot Spot and VRAM Junction temps)
  - **Individual CPU cores** (per-core temps on Intel, physical core loads on AMD Ryzen)
  - **NVMe / SATA drive temperatures**
  - **Memory (RAM)** DIMM temperatures (when supported by hardware) & live memory usage
- **Universal Fan Control (`Auto` / `50%` / `Max`):** Works across desktop motherboard SuperIO PWM headers, NVIDIA/AMD GPUs, USB fan controllers (via LibreHardwareMonitorLib), and Lenovo ThinkPad dual-fan Embedded Controllers (`0x2F` / `0x31` via signed PawnIO). Displays live fan RPMs, skips AIO water pump headers automatically, and always restores **BIOS Auto** on exit or shutdown.
- **Update notifications:** Checks GitHub Releases automatically (toggleable via right-click → *Auto-check for updates*) and alerts you when a new version is available.

## Installation
Download from the [Releases](../../releases) page:
- **Windows Installer (`TrayTemps-Setup.msi`):** Standard MSI package — installs to `C:\Program Files\TrayTemps` with a Start Menu shortcut and native Windows Apps & Features uninstaller.
- **Portable (`TrayTemps-vX.Y.Z-portable.zip`):** Extract anywhere and run `TrayTemps.exe`.

For full CPU core/Ryzen SMU, RAM, and ThinkPad EC fan sensors, install the official signed [PawnIO driver](https://github.com/namazso/PawnIO.Setup/releases/latest) (Windows 11 VBS / Core Isolation compatible), click **Run as Admin**, and enable **Start with Windows** in the right-click menu.

## Building from Source
Requires only Windows' built-in .NET Framework C# compiler (`csc.exe`) — no Visual Studio or SDK needed:

```powershell
.\build.bat
```

`build.ps1` automatically fetches `LibreHardwareMonitorLib` v0.9.6 and portable WiX 3.14 tools, compiles `TrayTemps.exe`, packages `dist\TrayTemps-vX.Y.Z-portable.zip`, and builds `dist\TrayTemps-Setup.msi`.

## License
MIT License — see [LICENSE](LICENSE). Uses [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0).
