using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using ZenControlS14.Core.Hardware;
using ZenControlS14.Core.Models;
using ZenControlS14.Core.Services;

namespace ZenControlS14.App.Native;

/// <summary>
/// Collects live CPU temp, dual-fan RPM, Intel RAPL CPU package wattage (via Windows EMI),
/// live CPU clock MHz (via CallNtPowerInformation), CPU load %, and battery wattage.
/// </summary>
public sealed class TelemetryService : IDisposable
{
    private readonly AsusAcpiProtocol _acpi;
    private readonly IWindowsPowerController _power;
    private readonly AsusEcHidFanProvider _ecHidFans;
    private readonly AsusWinIoFanProvider _winIoFans;
    private readonly ExternalSensorFanProvider _externalFans = new();

    public AsusEcHidFanProvider EcHidFans => _ecHidFans;
    public AsusWinIoFanProvider WinIoFans => _winIoFans;
    public ExternalSensorFanProvider ExternalFans => _externalFans;
    public string LastFanSensorSource { get; private set; } = "Probing...";

    // CPU usage delta state
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _hasCpuSample;

    // EMI CPU Power counter (Intel RAPL_Package0_PKG)
    private PerformanceCounter? _cpuPowerCounter;
    private bool _powerCounterInitStarted;
    private bool _powerCounterFailed;

    // Thermal Zone PerfCounter fallback
    private PerformanceCounter? _thermalZoneCounter;
    private bool _thermalZoneCounterFailed;

    private const int SystemBatteryStateInfo = 5;
    private const int ProcessorInformationLevel = 11;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out ulong idleTime, out ulong kernelTime, out ulong userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint CallNtPowerInformation(
        int informationLevel,
        IntPtr inputBuffer,
        uint inputBufferLength,
        IntPtr outputBuffer,
        uint outputBufferLength);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_BATTERY_STATE
    {
        [MarshalAs(UnmanagedType.U1)] public bool AcOnLine;
        [MarshalAs(UnmanagedType.U1)] public bool BatteryPresent;
        [MarshalAs(UnmanagedType.U1)] public bool Charging;
        [MarshalAs(UnmanagedType.U1)] public bool Discharging;
        public byte Spare1, Spare2, Spare3, Spare4;
        public uint MaxCapacity;
        public uint RemainingCapacity;
        public int Rate;
        public uint EstimatedTime;
        public uint DefaultAlert1;
        public uint DefaultAlert2;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESSOR_POWER_INFORMATION
    {
        public uint Number;
        public uint MaxMhz;
        public uint CurrentMhz;
        public uint MhzLimit;
        public uint MaxIdleState;
        public uint CurrentIdleState;
    }

    private bool _providersInitialized;

    public TelemetryService(AsusAcpiProtocol acpi, IWindowsPowerController power)
    {
        _acpi = acpi;
        _power = power;
        _ecHidFans = new AsusEcHidFanProvider();
        _winIoFans = new AsusWinIoFanProvider();
    }

    public void InitializeProviders()
    {
        if (_providersInitialized) return;
        _providersInitialized = true;

        if (_acpi.IsConnected && !_acpi.IsSimulated)
        {
            try { _acpi.DeviceInit(); } catch { }
            try { _ecHidFans.Initialize(); } catch { }
            try { _winIoFans.Initialize(); } catch { }
        }
        InitCpuPowerCounterAsync();
    }

    private void InitCpuPowerCounterAsync()
    {
        if (_powerCounterInitStarted) return;
        _powerCounterInitStarted = true;

        Task.Run(() =>
        {
            string[] candidates = ["RAPL_Package0_PKG", "CPU Power", "Apu Power", "Socket Power"];
            try
            {
                var cat = new PerformanceCounterCategory("Energy Meter");
                var instances = cat.GetInstanceNames();

                string? match = null;
                foreach (string c in candidates)
                {
                    match = instances.FirstOrDefault(i => i.Equals(c, StringComparison.OrdinalIgnoreCase));
                    if (match is not null) break;
                }
                match ??= instances.FirstOrDefault(i => i.Contains("PKG", StringComparison.OrdinalIgnoreCase));

                if (match is not null)
                {
                    var counter = new PerformanceCounter("Energy Meter", "Power", match, true);
                    counter.NextValue();
                    _cpuPowerCounter = counter;
                    return;
                }
            }
            catch { }

            _powerCounterFailed = true;
        });
    }

    public TelemetrySnapshot Capture()
    {
        // Layer 1: ATKACPI DSTS (0x00110013 / 0x00110014 / 0x00110031)
        int? fan1 = _acpi.GetFanRpm(FanChannel.PrimaryCpu);
        int? fan2 = _acpi.GetFanRpm(FanChannel.SecondaryAux) ?? _acpi.GetMidFanRpm();
        string fanSource = (fan1.HasValue || fan2.HasValue)
            ? (_acpi.IsSimulated ? "Simulated (UX5406AA)" : "ATKACPI (0x00110013/14)")
            : "Unavailable";

        if (!_acpi.IsSimulated && (!fan1.HasValue || !fan2.HasValue))
        {
            // Layer 2: ASUS EC Mailbox over HID (VID 0B05, PID 4543 — zero driver, zero admin)
            if (_ecHidFans.IsReady)
            {
                var (h1, h2) = _ecHidFans.ReadFans();
                if (!fan1.HasValue && h1.HasValue) fan1 = h1;
                if (!fan2.HasValue && h2.HasValue) fan2 = h2;
                if (h1.HasValue || h2.HasValue)
                    fanSource = fanSource == "Unavailable"
                        ? "ASUS EC HID (0B05:4543)"
                        : "ATKACPI + EC HID";
            }

            // Layer 3: ASUS DriverStore AsusWinIO64.dll (HealthyTable_FanRPM)
            if ((!fan1.HasValue || !fan2.HasValue) && _winIoFans.IsWinIoReady)
            {
                var (w1, w2) = _winIoFans.ReadWinIoFans();
                if (!fan1.HasValue && w1.HasValue) fan1 = w1;
                if (!fan2.HasValue && w2.HasValue) fan2 = w2;
                if (w1.HasValue || w2.HasValue)
                    fanSource = fanSource == "Unavailable"
                        ? "AsusWinIO64 (HealthyTable)"
                        : "ATKACPI + AsusWinIO64";
            }

            // Layer 4: ASUS WMI root\wmi AsusAtkWmi_WMNB
            if (!fan1.HasValue && !fan2.HasValue)
            {
                var (m1, m2) = _winIoFans.ReadWmiFans();
                if (m1.HasValue || m2.HasValue)
                {
                    fan1 = m1;
                    fan2 = m2;
                    fanSource = "ASUS WMI (AsusAtkWmi_WMNB)";
                }
            }

            // Layer 5: External read-only sensor bridges (HWiNFO64 Shared Memory / LHM WMI / Win32_Fan)
            if (!fan1.HasValue && !fan2.HasValue)
            {
                var (e1, e2, extSrc) = _externalFans.ReadFans();
                if (e1.HasValue || e2.HasValue)
                {
                    fan1 = e1;
                    fan2 = e2;
                    fanSource = extSrc ?? "External Sensor";
                }
            }
        }

        LastFanSensorSource = fanSource;

        double? cpuTemp = _acpi.GetAcpiTemperature(secondary: false)
                          ?? (!_acpi.IsSimulated ? _ecHidFans.ReadCpuTemp() : null)
                          ?? (!_acpi.IsSimulated ? _winIoFans.ReadWinIoCpuTemp() : null)
                          ?? ReadFallbackCpuTemp();
        double? auxTemp = _acpi.GetAcpiTemperature(secondary: true);
        double? cpuLoad = ReadCpuUsagePercent();
        int? cpuClock = ReadCpuClockMhz();
        double? cpuWatts = ReadCpuPackageWatts();

        bool onAc = true;
        int? batteryPct = null;
        double? batteryRateW = null;
        bool charging = false;

        if (GetSystemPowerStatus(out var pwr))
        {
            onAc = pwr.ACLineStatus == 1;
            if (pwr.BatteryLifePercent <= 100)
                batteryPct = pwr.BatteryLifePercent;
        }

        var bat = ReadBatteryState();
        if (bat.HasValue)
        {
            onAc = bat.Value.AcOnLine;
            charging = bat.Value.Charging;
            if (bat.Value.MaxCapacity > 0 && bat.Value.RemainingCapacity > 0)
                batteryPct = (int)Math.Clamp(Math.Round(100.0 * bat.Value.RemainingCapacity / bat.Value.MaxCapacity), 0, 100);

            // Rate is in mW; negative when discharging on most Windows ACPI battery drivers
            if (bat.Value.Rate != 0 && Math.Abs(bat.Value.Rate) < 250_000)
            {
                double watts = Math.Abs(bat.Value.Rate) / 1000.0;
                batteryRateW = bat.Value.Discharging ? -watts : (bat.Value.Charging ? watts : 0.0);
            }
        }

        return new TelemetrySnapshot
        {
            TimestampUtc = DateTime.UtcNow,
            CpuTempC = cpuTemp,
            SecondaryTempC = auxTemp,
            PrimaryFanRpm = fan1,
            SecondaryFanRpm = fan2,
            CpuUsagePercent = cpuLoad,
            CpuClockMhz = cpuClock,
            CpuPackageWatts = cpuWatts,
            OnAcPower = onAc,
            BatteryPercent = batteryPct,
            BatteryRateWatts = batteryRateW,
            IsCharging = charging,
            ActiveWindowsPowerMode = WindowsPowerService.FormatPowerModeLabel(_power.GetActivePowerModeGuid()),
            ActiveCpuBoost = _power.GetCpuBoostMode(),
            FanSensorSource = fanSource,
            IsSimulated = _acpi.IsSimulated
        };
    }

    private double? ReadCpuUsagePercent()
    {
        if (!GetSystemTimes(out ulong idle, out ulong kernel, out ulong user))
            return null;

        if (!_hasCpuSample)
        {
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasCpuSample = true;
            return null;
        }

        ulong idleDiff = idle - _prevIdle;
        ulong kernelDiff = kernel - _prevKernel;
        ulong userDiff = user - _prevUser;

        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;

        ulong total = kernelDiff + userDiff;
        if (total == 0) return 0;

        double busy = (double)(total - idleDiff) / total * 100.0;
        return Math.Clamp(Math.Round(busy, 1), 0.0, 100.0);
    }

    private static int? ReadCpuClockMhz()
    {
        try
        {
            int count = Environment.ProcessorCount;
            int elemSize = Marshal.SizeOf<PROCESSOR_POWER_INFORMATION>();
            int totalBytes = elemSize * count;
            IntPtr ptr = Marshal.AllocHGlobal(totalBytes);
            try
            {
                uint status = CallNtPowerInformation(ProcessorInformationLevel, IntPtr.Zero, 0, ptr, (uint)totalBytes);
                if (status != 0) return null;

                uint maxCurrent = 0;
                for (int i = 0; i < count; i++)
                {
                    var info = Marshal.PtrToStructure<PROCESSOR_POWER_INFORMATION>(ptr + i * elemSize);
                    if (info.CurrentMhz > maxCurrent)
                        maxCurrent = info.CurrentMhz;
                }
                return maxCurrent > 0 ? (int)maxCurrent : null;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
        catch
        {
            return null;
        }
    }

    private double? ReadCpuPackageWatts()
    {
        if (_powerCounterFailed || _cpuPowerCounter is null) return null;
        try
        {
            float mw = _cpuPowerCounter.NextValue();
            if (mw > 0 && mw < 200_000)
                return Math.Round(mw / 1000.0, 1);
        }
        catch
        {
            _powerCounterFailed = true;
        }
        return null;
    }

    private double? ReadFallbackCpuTemp()
    {
        if (!_thermalZoneCounterFailed)
        {
            try
            {
                if (_thermalZoneCounter is null)
                {
                    var cat = new PerformanceCounterCategory("Thermal Zone Information");
                    var names = cat.GetInstanceNames();
                    string? chosen = names.FirstOrDefault(n => n.Contains("THRM", StringComparison.OrdinalIgnoreCase))
                                     ?? names.FirstOrDefault();
                    if (chosen is not null)
                        _thermalZoneCounter = new PerformanceCounter("Thermal Zone Information", "Temperature", chosen, true);
                    else
                        _thermalZoneCounterFailed = true;
                }

                if (_thermalZoneCounter is not null)
                {
                    float kelvin = _thermalZoneCounter.NextValue();
                    double celsius = kelvin - 273.15;
                    if (celsius > 10 && celsius < 120)
                        return Math.Round(celsius, 1);
                }
            }
            catch
            {
                _thermalZoneCounterFailed = true;
            }
        }

        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            double best = -1;
            foreach (ManagementObject obj in searcher.Get().Cast<ManagementObject>())
            {
                using (obj)
                {
                    double c = (Convert.ToDouble(obj["CurrentTemperature"]) / 10.0) - 273.15;
                    if (c > 15 && c < 120 && c > best) best = c;
                }
            }
            if (best > 0) return Math.Round(best, 1);
        }
        catch { }

        return null;
    }

    private static SYSTEM_BATTERY_STATE? ReadBatteryState()
    {
        int size = Marshal.SizeOf<SYSTEM_BATTERY_STATE>();
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            uint status = CallNtPowerInformation(SystemBatteryStateInfo, IntPtr.Zero, 0, ptr, (uint)size);
            return status == 0 ? Marshal.PtrToStructure<SYSTEM_BATTERY_STATE>(ptr) : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public static (string Model, string Processor, string BiosVersion) QuerySystemIdentity()
    {
        string model = "Unknown";
        string cpu = "Unknown";
        string bios = "Unknown";

        try
        {
            using var s = new ManagementObjectSearcher("SELECT Model FROM Win32_ComputerSystem");
            foreach (ManagementObject obj in s.Get().Cast<ManagementObject>())
            {
                using (obj) model = obj["Model"]?.ToString()?.Trim() ?? model;
            }
        }
        catch { }

        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name FROM Win32_Processor");
            foreach (ManagementObject obj in s.Get().Cast<ManagementObject>())
            {
                using (obj) cpu = obj["Name"]?.ToString()?.Trim() ?? cpu;
            }
        }
        catch { }

        try
        {
            using var s = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion FROM Win32_BIOS");
            foreach (ManagementObject obj in s.Get().Cast<ManagementObject>())
            {
                using (obj) bios = obj["SMBIOSBIOSVersion"]?.ToString()?.Trim() ?? bios;
            }
        }
        catch { }

        return (model, cpu, bios);
    }

    /// <summary>
    /// Builds a compact, copyable hardware fan diagnostic summary including every non-zero endpoint
    /// in ASUS ACPI fan/thermal page 0x00110000..0x001100FF and all ASUS VID 0B05 HID interfaces.
    /// </summary>
    public string BuildFanDiagnosticsReport(HardwareCapabilities caps)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("=== ZenControl S14 Fan & Power Diagnostics ===");
        sb.AppendLine($"Model:    {caps.SystemModel}");
        sb.AppendLine($"CPU:      {caps.ProcessorName}");
        sb.AppendLine($"BIOS:     {caps.BiosVersion}");
        sb.AppendLine($"Elevated: {(caps.IsAdministrator ? "Administrator" : "Standard User")} | ATKACPI: {(caps.IsSimulated ? "Simulated" : caps.AcpiConnected ? "Connected" : "Disconnected")}");
        sb.AppendLine($"Active Fan Source: {LastFanSensorSource}");
        sb.AppendLine($"ATKACPI Raw32: Fan1(0x110013)=0x{_acpi.GetFanRpmRawUInt32(AsusAcpiConstants.CpuFanRpm):X8}, Fan2(0x110014)=0x{_acpi.GetFanRpmRawUInt32(AsusAcpiConstants.AuxFanRpm):X8}, Mid(0x110031)=0x{_acpi.GetFanRpmRawUInt32(AsusAcpiConstants.MidFanRpm):X8}");
        sb.AppendLine($"ASUS EC HID:   {_ecHidFans.StatusNote}");
        sb.AppendLine($"AsusWinIO64:   {_winIoFans.StatusNote} (Ver={_winIoFans.DiscoveredDllVersion ?? "N/A"})");
        sb.AppendLine($"External:      {_externalFans.StatusNote}");

        if (_acpi.IsConnected && !_acpi.IsSimulated)
        {
            var page11 = new List<string>();
            for (uint i = 0; i <= 0xFF; i++)
            {
                uint id = 0x00110000u + i;
                uint v = _acpi.DeviceGetRawUInt32(id);
                if (v != 0 && v != 0xFFFFFFFEu && v != 0xFFFFFFFFu)
                    page11.Add($"0x{id:X6}=0x{v:X}");
            }
            sb.AppendLine($"ACPI Page 0x0011xx responding ({page11.Count}): {(page11.Count > 0 ? string.Join(", ", page11) : "None")}");
        }

        if (_ecHidFans.DiscoveredAsusHidDevices.Count > 0)
        {
            sb.AppendLine("ASUS HID Interfaces (VID 0x0B05):");
            foreach (string dev in _ecHidFans.DiscoveredAsusHidDevices.Take(12))
                sb.AppendLine("  " + dev);
        }

        return sb.ToString();
    }

    public void Dispose()
    {
        _ecHidFans.Dispose();
        _winIoFans.Dispose();
        _cpuPowerCounter?.Dispose();
        _thermalZoneCounter?.Dispose();
    }
}
