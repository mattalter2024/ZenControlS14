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
    private readonly AsusWinIoFanProvider _winIoFans;

    public AsusWinIoFanProvider WinIoFans => _winIoFans;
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

    public TelemetryService(AsusAcpiProtocol acpi, IWindowsPowerController power)
    {
        _acpi = acpi;
        _power = power;
        _winIoFans = new AsusWinIoFanProvider();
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
        int? fan1 = _acpi.GetFanRpm(FanChannel.PrimaryCpu);
        int? fan2 = _acpi.GetFanRpm(FanChannel.SecondaryAux);
        string fanSource = (fan1.HasValue || fan2.HasValue)
            ? (_acpi.IsSimulated ? "Simulated (UX5406AA)" : "ATKACPI (0x00110013/14)")
            : "Unavailable";

        if (!_acpi.IsSimulated && (!fan1.HasValue || !fan2.HasValue))
        {
            if (_winIoFans.IsWinIoReady)
            {
                var (w1, w2) = _winIoFans.ReadWinIoFans();
                if (!fan1.HasValue && w1.HasValue) fan1 = w1;
                if (!fan2.HasValue && w2.HasValue) fan2 = w2;
                if (w1.HasValue || w2.HasValue)
                    fanSource = fanSource == "Unavailable"
                        ? "AsusWinIO64 (HealthyTable)"
                        : "ATKACPI + AsusWinIO64";
            }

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
        }

        LastFanSensorSource = fanSource;

        double? cpuTemp = _acpi.GetAcpiTemperature(secondary: false)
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

    public void Dispose()
    {
        _winIoFans.Dispose();
        _cpuPowerCounter?.Dispose();
        _thermalZoneCounter?.Dispose();
    }
}
