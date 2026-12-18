using System;
using System.Collections.Generic;
using System.Management;
using System.Threading;
using LibreHardwareMonitor.PawnIo;

namespace TrayTemps
{
    public enum FanMode
    {
        Auto = 0,
        Half = 1,
        Max = 2
    }

    public sealed class FanRpmReading
    {
        public string Label { get; set; }
        public int Rpm { get; set; }
    }

    public sealed class FanStatus
    {
        public bool IsThinkPad { get; set; }
        public bool IsControlAvailable { get; set; }
        public int ControllableCount { get; set; }
        public FanMode Mode { get; set; }
        public List<FanRpmReading> Fans { get; set; }
        public string LastError { get; set; }

        public FanStatus()
        {
            Mode = FanMode.Auto;
            Fans = new List<FanRpmReading>();
        }
    }

    /// <summary>
    /// Controls dual-fan ThinkPad Embedded Controller (EC) registers via LibreHardwareMonitor's signed PawnIO LpcAcpiEc module.
    /// Registers (standard ThinkPad ACPI EC spec):
    ///   0x2F = Fan control (0x40 = Full Speed / Disengaged, 0x80 = BIOS Auto)
    ///   0x31 = Fan select on dual-fan ThinkPads (bit 0: 0 = Fan 1, 1 = Fan 2)
    ///   0x84 / 0x85 = Fan tachometer RPM (little-endian 16-bit) for the currently selected fan
    /// </summary>
    public sealed class ThinkPadFanController : IDisposable
    {
        private const byte EC_DATA_PORT = 0x62;
        private const byte EC_CMD_PORT = 0x66;

        private const byte EC_STATUS_OBF = 0x01; // Output buffer full (ready to read)
        private const byte EC_STATUS_IBF = 0x02; // Input buffer full (busy)

        private const byte EC_CMD_READ = 0x80;
        private const byte EC_CMD_WRITE = 0x81;

        private const byte REG_FAN_CTRL = 0x2F;
        private const byte REG_FAN_SELECT = 0x31;
        private const byte REG_FAN_RPM_LO = 0x84;
        private const byte REG_FAN_RPM_HI = 0x85;

        private const byte FAN_MODE_MAX = 0x40;  // Disengaged / Full Speed
        private const byte FAN_MODE_HALF = 0x04; // Level 4 of 7 (~50%)
        private const byte FAN_MODE_AUTO = 0x80; // BIOS Automatic control

        private readonly object _sync = new object();
        private readonly bool _isThinkPad;
        private readonly bool _isAdmin;
        private LpcAcpiEc _ec;
        private FanMode _mode = FanMode.Auto;
        private bool _disposed;
        private string _lastError;

        public bool IsThinkPad { get { return _isThinkPad; } }
        public FanMode Mode { get { lock (_sync) { return _mode; } } }

        public ThinkPadFanController(bool isAdmin)
        {
            _isAdmin = isAdmin;
            _isThinkPad = DetectThinkPad();
            TryInitializeEc();
        }

        private static bool DetectThinkPad()
        {
            try
            {
                bool isLenovo = false;
                using (var s = new ManagementObjectSearcher("SELECT Manufacturer FROM Win32_ComputerSystem"))
                using (var r = s.Get())
                {
                    foreach (ManagementBaseObject o in r)
                    {
                        string m = (o["Manufacturer"] ?? "").ToString();
                        if (m.IndexOf("LENOVO", StringComparison.OrdinalIgnoreCase) >= 0)
                            isLenovo = true;
                    }
                }
                if (!isLenovo) return false;

                using (var s = new ManagementObjectSearcher("SELECT Version FROM Win32_ComputerSystemProduct"))
                using (var r = s.Get())
                {
                    foreach (ManagementBaseObject o in r)
                    {
                        string v = (o["Version"] ?? "").ToString();
                        if (v.IndexOf("ThinkPad", StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private bool TryInitializeEc()
        {
            if (!_isThinkPad || !_isAdmin) return false;
            if (_ec != null) return true;

            try
            {
                if (!PawnIo.IsInstalled) return false;
                _ec = new LpcAcpiEc();
                _lastError = null;
                return true;
            }
            catch (Exception ex)
            {
                _ec = null;
                _lastError = ex.Message;
                return false;
            }
        }

        private static byte ModeToEcByte(FanMode mode)
        {
            switch (mode)
            {
                case FanMode.Max: return FAN_MODE_MAX;
                case FanMode.Half: return FAN_MODE_HALF;
                default: return FAN_MODE_AUTO;
            }
        }

        public bool SetMode(FanMode mode, out string error)
        {
            error = null;
            lock (_sync)
            {
                if (_disposed)
                {
                    error = "Controller closed.";
                    return false;
                }

                if (!_isThinkPad)
                {
                    error = "ThinkPad EC controller not present.";
                    return false;
                }

                if (!TryInitializeEc())
                {
                    error = !PawnIo.IsInstalled
                        ? "Install the PawnIO driver first to enable fan control."
                        : (!_isAdmin ? "Restart TrayTemps as Administrator to enable fan control." : "Could not initialize PawnIO EC driver.");
                    return false;
                }

                bool ok = WriteDualFanMode(ModeToEcByte(mode));
                if (!ok)
                {
                    error = "Embedded Controller did not respond (busy). Please try again.";
                    _lastError = error;
                    return false;
                }

                _mode = mode;
                _lastError = null;
                return true;
            }
        }

        public FanStatus PollStatus()
        {
            lock (_sync)
            {
                var status = new FanStatus
                {
                    IsThinkPad = _isThinkPad,
                    Mode = _mode,
                    LastError = _lastError
                };

                if (_disposed || !_isThinkPad || !TryInitializeEc())
                {
                    status.IsControlAvailable = false;
                    return status;
                }

                status.IsControlAvailable = true;
                status.ControllableCount = 2;

                try
                {
                    // Re-assert manual mode on each tick so ThinkPad EC doesn't auto-revert
                    if (_mode != FanMode.Auto)
                    {
                        WriteDualFanMode(ModeToEcByte(_mode));
                    }

                    // Read Fan 1 & Fan 2 RPM
                    byte origSelect;
                    if (ReadEcByte(REG_FAN_SELECT, out origSelect))
                    {
                        int? rpm1 = null;
                        if (WriteEcByte(REG_FAN_SELECT, (byte)(origSelect & 0xFE)))
                        {
                            rpm1 = ReadCurrentFanRpm();
                            if (rpm1.HasValue)
                                status.Fans.Add(new FanRpmReading { Label = "Fan 1", Rpm = rpm1.Value });
                        }

                        if (WriteEcByte(REG_FAN_SELECT, (byte)(origSelect | 0x01)))
                        {
                            int? rpm2 = ReadCurrentFanRpm();
                            if (rpm2.HasValue && (!rpm1.HasValue || rpm2.Value != rpm1.Value || rpm2.Value > 0))
                                status.Fans.Add(new FanRpmReading { Label = "Fan 2", Rpm = rpm2.Value });
                        }

                        // Always restore fan select register back to Fan 1
                        WriteEcByte(REG_FAN_SELECT, (byte)(origSelect & 0xFE));
                    }
                    else
                    {
                        int? rpm1 = ReadCurrentFanRpm();
                        if (rpm1.HasValue)
                            status.Fans.Add(new FanRpmReading { Label = "Fan 1", Rpm = rpm1.Value });
                    }
                }
                catch (Exception ex)
                {
                    status.LastError = ex.Message;
                }

                return status;
            }
        }

        private bool WriteDualFanMode(byte mode)
        {
            byte origSelect;
            if (ReadEcByte(REG_FAN_SELECT, out origSelect))
            {
                bool ok1 = WriteEcByte(REG_FAN_SELECT, (byte)(origSelect & 0xFE)) && WriteEcByte(REG_FAN_CTRL, mode);
                bool ok2 = WriteEcByte(REG_FAN_SELECT, (byte)(origSelect | 0x01)) && WriteEcByte(REG_FAN_CTRL, mode);
                WriteEcByte(REG_FAN_SELECT, (byte)(origSelect & 0xFE));
                return ok1 || ok2;
            }

            return WriteEcByte(REG_FAN_CTRL, mode);
        }

        private int? ReadCurrentFanRpm()
        {
            byte lo, hi;
            if (ReadEcByte(REG_FAN_RPM_LO, out lo) && ReadEcByte(REG_FAN_RPM_HI, out hi))
            {
                int rpm = (hi << 8) | lo;
                if (rpm >= 0 && rpm <= 15000)
                    return rpm;
            }
            return null;
        }

        private bool ReadEcByte(byte reg, out byte value)
        {
            value = 0;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (TryWithEcMutex(() =>
                {
                    if (!WaitIbfClear()) return false;
                    // Drain any stale byte in output buffer
                    if ((_ec.ReadPort(EC_CMD_PORT) & EC_STATUS_OBF) != 0)
                        _ec.ReadPort(EC_DATA_PORT);

                    _ec.WritePort(EC_CMD_PORT, EC_CMD_READ);
                    if (!WaitIbfClear()) return false;
                    _ec.WritePort(EC_DATA_PORT, reg);
                    if (!WaitObfSet()) return false;
                    return true;
                }, out value, true))
                {
                    return true;
                }
                Thread.Sleep(4);
            }
            return false;
        }

        private bool WriteEcByte(byte reg, byte data)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                byte unused;
                if (TryWithEcMutex(() =>
                {
                    if (!WaitIbfClear()) return false;
                    _ec.WritePort(EC_CMD_PORT, EC_CMD_WRITE);
                    if (!WaitIbfClear()) return false;
                    _ec.WritePort(EC_DATA_PORT, reg);
                    if (!WaitIbfClear()) return false;
                    _ec.WritePort(EC_DATA_PORT, data);
                    if (!WaitIbfClear()) return false;
                    return true;
                }, out unused, false))
                {
                    return true;
                }
                Thread.Sleep(4);
            }
            return false;
        }

        private bool TryWithEcMutex(Func<bool> action, out byte readResult, bool performRead)
        {
            readResult = 0;
            Mutex ecMutex = null;
            bool acquired = false;
            try
            {
                bool createdNew;
                ecMutex = new Mutex(false, @"Global\Access_EC", out createdNew);
                try { acquired = ecMutex.WaitOne(150); }
                catch (AbandonedMutexException) { acquired = true; }

                if (!acquired) return false;
                if (!action()) return false;
                if (performRead)
                    readResult = _ec.ReadPort(EC_DATA_PORT);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (acquired && ecMutex != null)
                {
                    try { ecMutex.ReleaseMutex(); } catch { }
                }
                if (ecMutex != null)
                    ecMutex.Dispose();
            }
        }

        private bool WaitIbfClear()
        {
            for (int i = 0; i < 4000; i++)
            {
                if ((_ec.ReadPort(EC_CMD_PORT) & EC_STATUS_IBF) == 0)
                    return true;
                Thread.SpinWait(20);
            }
            return false;
        }

        private bool WaitObfSet()
        {
            for (int i = 0; i < 4000; i++)
            {
                if ((_ec.ReadPort(EC_CMD_PORT) & EC_STATUS_OBF) != 0)
                    return true;
                Thread.SpinWait(20);
            }
            return false;
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;

                // Safety: always return fans to BIOS Auto when TrayTemps closes
                if (_mode != FanMode.Auto && _ec != null)
                {
                    try { WriteDualFanMode(FAN_MODE_AUTO); } catch { }
                    _mode = FanMode.Auto;
                }

                _disposed = true;
                if (_ec != null)
                {
                    try { _ec.Close(); } catch { }
                    _ec = null;
                }
            }
        }
    }
}
