# TrayTemps

A lightweight, discreet Windows 11 system tray thermal & fan monitor written in C# (.NET Framework 4.7.2) powered by [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) and the signed [PawnIO](https://pawnio.eu/) driver.

## Features
- **Discreet system tray readout (°C):** Displays **CPU** (top, sky-blue accent) and **GPU** (bottom, emerald accent) temperatures in a crisp pixel-aligned icon—or switch to **Two Separate Icons (CPU + GPU)** via right-click → *Tray Style*. Automatically adapts to Windows Light or Dark taskbar themes and shifts to amber (≥72 °C) / red (≥85 °C) under load.
- **Click-to-expand Windows 11 flyout:** Borderless dark-mode popup (no taskbar button or Alt+Tab clutter; click away or press `Esc` to hide) showing:
  - **CPU & GPU summary cards** with live **2-minute background sparkline graphs** and thermal bars
  - **GPU details** (Hot Spot and VRAM Junction temperatures where supported)
  - **Individual CPU core temperatures** (`Core 1` .. `Core N`)
  - **NVMe / SATA drive temperatures**
  - **Memory (RAM)** DIMM temperatures (when supported by hardware) & live memory usage
- **ThinkPad Dual-Fan Max Control:** On supported Lenovo ThinkPads (e.g., ThinkPad P15 Gen 1), displays live dual-fan RPM and includes a **Fan Max** toggle (Embedded Controller `0x2F` / `0x31` via signed PawnIO) that automatically restores **BIOS Auto** on toggle-off, exit, or shutdown.
- **Right-click menu:** Toggle **Fan Max**, switch **Tray Style**, adjust refresh interval (`1s` / `2s` / `5s`), configure **Start with Windows**, and toggle **Auto-update** (checks GitHub Releases automatically and updates silently in the background when elevated).

## Installation
Download and run **`TrayTemps-Setup.exe`** from the [Releases](../../releases) page:
- Installs to `C:\Program Files\TrayTemps` with Start Menu / optional Desktop shortcuts and a standard Windows Apps & Features uninstaller.
- Configures an elevated Windows Task Scheduler logon task so TrayTemps starts silently with full sensors and no UAC prompt.
- Optionally installs the signed **PawnIO** driver (Windows 11 VBS / Core Isolation compatible) if not already present.

Silent flags:
```powershell
.\TrayTemps-Setup.exe --silent
"C:\Program Files\TrayTemps\Uninstall.exe" --uninstall --silent
```

## Building from Source
Requires only Windows' built-in .NET Framework C# compiler (`csc.exe`)—no Visual Studio or .NET SDK needed:

```powershell
.\build.bat
```

`build.ps1` automatically fetches `LibreHardwareMonitorLib` v0.9.6 into `lib/`, compiles `TrayTemps.exe`, and packages the single-file installer at `dist\TrayTemps-Setup.exe`.

## License
MIT License — see [LICENSE](LICENSE). Uses [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0).
