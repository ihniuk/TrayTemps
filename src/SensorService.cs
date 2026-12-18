using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.PawnIo;

namespace TrayTemps
{
    public sealed class CoreReading
    {
        public int Index { get; set; }
        public string Label { get; set; }
        public float? TempC { get; set; }
        public float? LoadPct { get; set; }
    }

    public sealed class GpuReading
    {
        public string Name { get; set; }
        public bool IsDiscrete { get; set; }
        public float? CoreTempC { get; set; }
        public float? HotSpotTempC { get; set; }
        public float? MemoryTempC { get; set; }
        public float? LoadPct { get; set; }
    }

    public sealed class DriveReading
    {
        public string Name { get; set; }
        public float? TempC { get; set; }
    }

    public sealed class RamTempReading
    {
        public string Name { get; set; }
        public float? TempC { get; set; }
    }

    public sealed class ThermalSnapshot
    {
        public DateTime Timestamp { get; set; }
        public bool IsAdmin { get; set; }
        public bool IsPawnIoInstalled { get; set; }

        public string CpuName { get; set; }
        public float? CpuTempC { get; set; }
        public bool CpuTempIsAcpiFallback { get; set; }
        public float? CpuLoadPct { get; set; }
        public List<CoreReading> Cores { get; set; }

        public List<GpuReading> Gpus { get; set; }
        public float? PrimaryGpuTempC { get; set; }
        public string PrimaryGpuName { get; set; }
        public float? PrimaryGpuLoadPct { get; set; }

        public List<DriveReading> Drives { get; set; }
        public List<RamTempReading> RamTemps { get; set; }
        public List<float> CpuTempHistory { get; set; }
        public List<float> GpuTempHistory { get; set; }
        public double RamUsedGb { get; set; }
        public double RamTotalGb { get; set; }
        public double RamLoadPct { get; set; }
        public FanStatus Fan { get; set; }

        public ThermalSnapshot()
        {
            Timestamp = DateTime.Now;
            Cores = new List<CoreReading>();
            Gpus = new List<GpuReading>();
            Drives = new List<DriveReading>();
            RamTemps = new List<RamTempReading>();
            CpuTempHistory = new List<float>();
            GpuTempHistory = new List<float>();
        }
    }

    public sealed class SensorService : IDisposable
    {
        private sealed class UpdateVisitor : IVisitor
        {
            public void VisitComputer(IComputer computer)
            {
                computer.Traverse(this);
            }

            public void VisitHardware(IHardware hardware)
            {
                try { hardware.Update(); } catch { }
                foreach (IHardware sub in hardware.SubHardware)
                    sub.Accept(this);
            }

            public void VisitSensor(ISensor sensor) { }
            public void VisitParameter(IParameter parameter) { }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        private readonly Computer _computer;
        private readonly UpdateVisitor _visitor = new UpdateVisitor();
        private readonly object _lock = new object();
        private readonly List<string> _fallbackDriveNames = new List<string>();
        private readonly Queue<float> _cpuHistory = new Queue<float>();
        private readonly Queue<float> _gpuHistory = new Queue<float>();
        private const int MaxHistoryPoints = 60;
        private readonly ThinkPadFanController _fanController;
        private readonly bool _isAdmin;
        private bool _disposed;

        private static readonly Regex CoreNumberRegex = new Regex(@"Core\s*#(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public bool IsAdmin { get { return _isAdmin; } }
        public bool IsFanMaxEnabled { get { return _fanController.IsMaxEnabled; } }
        public bool IsThinkPad { get { return _fanController.IsThinkPad; } }

        public bool SetFanMax(bool enable, out string error)
        {
            return _fanController.SetMaxFan(enable, out error);
        }

        public static bool CheckIsAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool CheckPawnIoInstalled()
        {
            try
            {
                return PawnIo.IsInstalled;
            }
            catch
            {
                return false;
            }
        }

        public SensorService()
        {
            _isAdmin = CheckIsAdmin();
            _fanController = new ThinkPadFanController(_isAdmin);
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true,
                IsStorageEnabled = true,
                IsMotherboardEnabled = true,
                IsControllerEnabled = false,
                IsNetworkEnabled = false,
                IsBatteryEnabled = false,
                IsPsuEnabled = false
            };

            try
            {
                _computer.Open();
            }
            catch
            {
                // Keep service alive so fallback sensors still work.
            }

            LoadFallbackDriveNames();
        }

        private void LoadFallbackDriveNames()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT Model FROM Win32_DiskDrive"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementBaseObject obj in results)
                    {
                        string model = (obj["Model"] ?? "").ToString().Trim();
                        if (!string.IsNullOrEmpty(model))
                            _fallbackDriveNames.Add(CleanHardwareName(model));
                    }
                }
            }
            catch
            {
            }
        }

        public ThermalSnapshot ReadSnapshot()
        {
            lock (_lock)
            {
                var snap = new ThermalSnapshot
                {
                    Timestamp = DateTime.Now,
                    IsAdmin = _isAdmin,
                    IsPawnIoInstalled = CheckPawnIoInstalled()
                };

                if (_disposed)
                    return snap;

                try
                {
                    _computer.Accept(_visitor);
                }
                catch
                {
                }

                var coreMap = new Dictionary<int, CoreReading>();
                float? cpuPackage = null;
                float? cpuCoreMax = null;
                float? cpuCoreAvg = null;

                foreach (IHardware hw in _computer.Hardware)
                {
                    switch (hw.HardwareType)
                    {
                        case HardwareType.Cpu:
                            ReadCpu(hw, snap, coreMap, ref cpuPackage, ref cpuCoreMax, ref cpuCoreAvg);
                            break;

                        case HardwareType.GpuNvidia:
                        case HardwareType.GpuAmd:
                        case HardwareType.GpuIntel:
                            ReadGpu(hw, snap);
                            break;

                        case HardwareType.Storage:
                            ReadStorage(hw, snap);
                            break;

                        case HardwareType.Memory:
                            ReadMemory(hw, snap);
                            break;

                        case HardwareType.Motherboard:
                            ReadMotherboardSubHardware(hw, snap);
                            break;
                    }
                }

                // Finalize CPU cores sorted by core number
                snap.Cores = coreMap.Values.OrderBy(c => c.Index).ToList();

                // Pick best CPU summary temperature
                if (cpuPackage.HasValue)
                    snap.CpuTempC = cpuPackage;
                else if (cpuCoreMax.HasValue)
                    snap.CpuTempC = cpuCoreMax;
                else if (cpuCoreAvg.HasValue)
                    snap.CpuTempC = cpuCoreAvg;
                else
                {
                    var anyCore = snap.Cores.FirstOrDefault(c => c.TempC.HasValue);
                    if (anyCore != null)
                        snap.CpuTempC = snap.Cores.Where(c => c.TempC.HasValue).Max(c => c.TempC);
                }

                // Fallback to Windows Thermal Zone (ACPI) if MSR/PawnIO isn't active yet
                if (!snap.CpuTempC.HasValue)
                {
                    float? tzTemp = ReadAcpiThermalZoneFallback();
                    if (tzTemp.HasValue)
                    {
                        snap.CpuTempC = tzTemp;
                        snap.CpuTempIsAcpiFallback = true;
                    }
                }

                // Pick primary GPU (prefer discrete NVIDIA/AMD with a valid temperature)
                var primaryGpu = snap.Gpus
                    .OrderByDescending(g => g.IsDiscrete)
                    .ThenByDescending(g => g.CoreTempC.HasValue)
                    .FirstOrDefault();

                if (primaryGpu != null)
                {
                    snap.PrimaryGpuName = primaryGpu.Name;
                    snap.PrimaryGpuTempC = primaryGpu.CoreTempC;
                    snap.PrimaryGpuLoadPct = primaryGpu.LoadPct;
                }

                // Fallback drive names if storage sensors require admin
                if (snap.Drives.Count == 0 && _fallbackDriveNames.Count > 0)
                {
                    foreach (string name in _fallbackDriveNames)
                    {
                        snap.Drives.Add(new DriveReading { Name = name, TempC = null });
                    }
                }

                // Physical memory usage via Win32 API
                ReadMemoryUsage(snap);

                // ThinkPad dual-fan RPM & Max Fan status
                snap.Fan = _fanController.PollStatus();

                // Update rolling temperature histories for tile background sparklines
                if (snap.CpuTempC.HasValue)
                    PushHistory(_cpuHistory, snap.CpuTempC.Value);
                if (snap.PrimaryGpuTempC.HasValue)
                    PushHistory(_gpuHistory, snap.PrimaryGpuTempC.Value);

                snap.CpuTempHistory = new List<float>(_cpuHistory);
                snap.GpuTempHistory = new List<float>(_gpuHistory);

                return snap;
            }
        }

        private void ReadCpu(
            IHardware hw,
            ThermalSnapshot snap,
            Dictionary<int, CoreReading> coreMap,
            ref float? cpuPackage,
            ref float? cpuCoreMax,
            ref float? cpuCoreAvg)
        {
            if (string.IsNullOrEmpty(snap.CpuName))
                snap.CpuName = CleanHardwareName(hw.Name);

            var threadLoadsByCore = new Dictionary<int, List<float>>();

            foreach (ISensor s in hw.Sensors)
            {
                if (s.SensorType == SensorType.Temperature)
                {
                    if (s.Name.IndexOf("Distance to TjMax", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;

                    if (s.Name.IndexOf("Package", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        s.Name.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        s.Name.IndexOf("Tdie", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (IsValidTemp(s.Value)) cpuPackage = s.Value;
                    }
                    else if (s.Name.Equals("Core Max", StringComparison.OrdinalIgnoreCase))
                    {
                        if (IsValidTemp(s.Value)) cpuCoreMax = s.Value;
                    }
                    else if (s.Name.Equals("Core Average", StringComparison.OrdinalIgnoreCase))
                    {
                        if (IsValidTemp(s.Value)) cpuCoreAvg = s.Value;
                    }
                    else
                    {
                        Match m = CoreNumberRegex.Match(s.Name);
                        if (m.Success)
                        {
                            int idx = int.Parse(m.Groups[1].Value);
                            CoreReading cr;
                            if (!coreMap.TryGetValue(idx, out cr))
                            {
                                cr = new CoreReading { Index = idx, Label = "Core " + idx };
                                coreMap[idx] = cr;
                            }
                            if (IsValidTemp(s.Value))
                                cr.TempC = s.Value;
                        }
                    }
                }
                else if (s.SensorType == SensorType.Load)
                {
                    if (s.Name.Equals("CPU Total", StringComparison.OrdinalIgnoreCase))
                    {
                        if (s.Value.HasValue) snap.CpuLoadPct = s.Value.Value;
                    }
                    else
                    {
                        Match m = CoreNumberRegex.Match(s.Name);
                        if (m.Success && s.Value.HasValue)
                        {
                            int idx = int.Parse(m.Groups[1].Value);
                            List<float> list;
                            if (!threadLoadsByCore.TryGetValue(idx, out list))
                            {
                                list = new List<float>();
                                threadLoadsByCore[idx] = list;
                            }
                            list.Add(s.Value.Value);
                        }
                    }
                }
            }

            foreach (var kvp in threadLoadsByCore)
            {
                CoreReading cr;
                if (!coreMap.TryGetValue(kvp.Key, out cr))
                {
                    cr = new CoreReading { Index = kvp.Key, Label = "Core " + kvp.Key };
                    coreMap[kvp.Key] = cr;
                }
                cr.LoadPct = kvp.Value.Average();
            }
        }

        private void ReadGpu(IHardware hw, ThermalSnapshot snap)
        {
            bool isDiscrete = hw.HardwareType == HardwareType.GpuNvidia || hw.HardwareType == HardwareType.GpuAmd;
            var gpu = new GpuReading
            {
                Name = CleanHardwareName(hw.Name),
                IsDiscrete = isDiscrete
            };

            foreach (ISensor s in hw.Sensors)
            {
                if (s.SensorType == SensorType.Temperature && IsValidTemp(s.Value))
                {
                    if (s.Name.IndexOf("Hot Spot", StringComparison.OrdinalIgnoreCase) >= 0)
                        gpu.HotSpotTempC = s.Value;
                    else if (s.Name.IndexOf("Memory", StringComparison.OrdinalIgnoreCase) >= 0)
                        gpu.MemoryTempC = s.Value;
                    else if (s.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 || !gpu.CoreTempC.HasValue)
                        gpu.CoreTempC = s.Value;
                }
                else if (s.SensorType == SensorType.Load && s.Value.HasValue)
                {
                    if (s.Name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase))
                        gpu.LoadPct = s.Value.Value;
                    else if (!gpu.LoadPct.HasValue && s.Name.Equals("D3D 3D", StringComparison.OrdinalIgnoreCase))
                        gpu.LoadPct = s.Value.Value;
                }
            }

            // Only include GPUs that have a temperature sensor or are discrete
            if (gpu.CoreTempC.HasValue || gpu.IsDiscrete)
            {
                snap.Gpus.Add(gpu);
            }
        }

        private void ReadStorage(IHardware hw, ThermalSnapshot snap)
        {
            float? bestTemp = null;
            foreach (ISensor s in hw.Sensors)
            {
                if (s.SensorType == SensorType.Temperature && IsValidTemp(s.Value))
                {
                    if (s.Name.Equals("Temperature", StringComparison.OrdinalIgnoreCase) ||
                        s.Name.IndexOf("Composite", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        bestTemp = s.Value;
                        break;
                    }
                    if (!bestTemp.HasValue)
                        bestTemp = s.Value;
                }
            }

            snap.Drives.Add(new DriveReading
            {
                Name = CleanHardwareName(hw.Name),
                TempC = bestTemp
            });
        }

        private void ReadMemory(IHardware hw, ThermalSnapshot snap)
        {
            foreach (ISensor s in hw.Sensors)
            {
                if (s.SensorType == SensorType.Temperature && IsValidTemp(s.Value))
                {
                    string label = string.IsNullOrWhiteSpace(hw.Name) || hw.Name.IndexOf("Memory", StringComparison.OrdinalIgnoreCase) >= 0
                        ? s.Name
                        : hw.Name + " " + s.Name;

                    snap.RamTemps.Add(new RamTempReading
                    {
                        Name = CleanHardwareName(label),
                        TempC = s.Value
                    });
                }
            }
        }

        private void ReadMotherboardSubHardware(IHardware hw, ThermalSnapshot snap)
        {
            foreach (IHardware sub in hw.SubHardware)
            {
                foreach (ISensor s in sub.Sensors)
                {
                    if (s.SensorType == SensorType.Temperature && IsValidTemp(s.Value))
                    {
                        if (s.Name.IndexOf("DIMM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            s.Name.IndexOf("DRAM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            s.Name.IndexOf("RAM", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            snap.RamTemps.Add(new RamTempReading
                            {
                                Name = CleanHardwareName(s.Name),
                                TempC = s.Value
                            });
                        }
                    }
                }
            }
        }

        private float? ReadAcpiThermalZoneFallback()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
                using (var results = searcher.Get())
                {
                    float? maxTemp = null;
                    foreach (ManagementBaseObject obj in results)
                    {
                        object raw = obj["Temperature"];
                        if (raw == null) continue;
                        double kelvin;
                        if (double.TryParse(raw.ToString(), out kelvin) && kelvin > 200 && kelvin < 450)
                        {
                            float c = (float)(kelvin - 273.15);
                            if (IsValidTemp(c) && (!maxTemp.HasValue || c > maxTemp.Value))
                                maxTemp = c;
                        }
                    }
                    return maxTemp;
                }
            }
            catch
            {
                return null;
            }
        }

        private void ReadMemoryUsage(ThermalSnapshot snap)
        {
            try
            {
                var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
                {
                    const double gb = 1024.0 * 1024.0 * 1024.0;
                    snap.RamTotalGb = mem.ullTotalPhys / gb;
                    snap.RamUsedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / gb;
                    snap.RamLoadPct = (snap.RamUsedGb / snap.RamTotalGb) * 100.0;
                }
            }
            catch
            {
            }
        }

        private static void PushHistory(Queue<float> queue, float value)
        {
            queue.Enqueue(value);
            while (queue.Count > MaxHistoryPoints)
                queue.Dequeue();
        }

        private static bool IsValidTemp(float? value)
        {
            return value.HasValue && !float.IsNaN(value.Value) && !float.IsInfinity(value.Value) && value.Value > 0f && value.Value < 135f;
        }

        private static string CleanHardwareName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Unknown";
            string s = raw.Trim();
            s = s.Replace("(R)", "").Replace("(TM)", "").Replace("  ", " ").Trim();
            return s;
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                try { _fanController.Dispose(); } catch { }
                try { _computer.Close(); } catch { }
            }
        }
    }
}
