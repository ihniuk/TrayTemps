# TrayTemps

A lightweight, discreet Windows 11 system tray thermal & fan monitor written in C# (.NET Framework 4.7.2) powered by [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) and the signed [PawnIO](https://pawnio.eu/) driver.

## Features
- **Discreet system tray readout (°C):** Displays **CPU** (top, sky-blue accent) and **GPU** (bottom, emerald accent) temperatures in a crisp pixel-aligned icon—or switch to **Two Separate Icons (CPU + GPU)** via right-click → *Tray Style*. Automatically adapts to Windows Light or Dark taskbar themes and shifts to amber (≥72 °C) / red (≥85 °C) under load.
- **Click-to-expand Windows 11 flyout:** Borderless dark-mode popup (no taskbar button or Alt+Tab clutter; click away or press `Esc` to hide) showing:
  - **CPU & GPU summary cards** with live **2-minute background sparkline graphs** and thermal bars
  - **CPU Dies** (AMD Ryzen CCD1/CCD2 temps) & **GPU Details** (Hot Spot and VRAM Junction temps)
  - **Individual CPU cores** (per-core temps on Intel, physical core loads on AMD Ryzen)
  - **NVMe / SATA drive temperatures**
  - **Memory (RAM)** DIMM temperatures (when supported by hardware) & live memory usage
- **ThinkPad Dual-Fan Max Control:** On supported Lenovo ThinkPads (e.g., ThinkPad P15 Gen 1), displays live dual-fan RPM and includes a **Fan Max** toggle (Embedded Controller `0x2F` / `0x31` via signed PawnIO) that automatically restores **BIOS Auto** on toggle-off, exit, or shutdown.
- **Update notifications:** Checks GitHub Releases automatically (toggleable via right-click → *Auto-check for updates*) and alerts you when a new version is available.

## Installation
Download from the [Releases](../../releases) page:
- **Installer (`TrayTemps-Setup.exe`):** Standard Inno Setup installer — installs to `C:\Program Files\TrayTemps`, adds Start Menu shortcuts and an Apps & Features uninstaller, and configures optional silent elevated autostart.
- **Portable (`TrayTemps-vX.Y.Z-portable.zip`):** Extract anywhere and run `TrayTemps.exe`.

For full CPU core/Ryzen SMU, RAM, and ThinkPad EC fan sensors, install the official signed [PawnIO driver](https://github.com/namazso/PawnIO.Setup/releases/latest) (Windows 11 VBS / Core Isolation compatible) and run TrayTemps as Administrator.

## Building from Source
Requires Windows' built-in .NET Framework C# compiler (`csc.exe`) and [Inno Setup 6](https://jrsoftware.org/isinfo.php) (optional, for the installer):

```powershell
.\build.bat
```

`build.ps1` automatically fetches `LibreHardwareMonitorLib` v0.9.6 into `lib/`, compiles `TrayTemps.exe`, packages `dist\TrayTemps-vX.Y.Z-portable.zip`, and builds `dist\TrayTemps-Setup.exe` via Inno Setup.

## License
MIT License — see [LICENSE](LICENSE). Uses [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0).
