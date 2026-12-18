namespace ZenControlS14.Core.Hardware;

/// <summary>
/// Verified ASUS ATKACPI IOCTL, method IDs, and device endpoint constants relevant to Zenbook S 14 (UX5406AA).
/// </summary>
public static class AsusAcpiConstants
{
    public const string DevicePath = @"\\.\ATKACPI";
    public const uint IoctlCode = 0x0022240C;

    // ACPI WMI method IDs (ASCII little-endian)
    public const uint MethodDsts = 0x53545344; // "DSTS" - Device Status (Read)
    public const uint MethodDevs = 0x53564544; // "DEVS" - Device Set (Write)
    public const uint MethodInit = 0x54494E49; // "INIT" - Initialize
    public const uint MethodWdog = 0x474F4457; // "WDOG" - Watchdog

    // Thermal / Performance Modes
    public const uint VivoBookThermalMode = 0x00110019; // Zenbook / VivoBook: 0=Standard, 1=Whisper, 2=Performance, 3=Full-Speed
    public const uint RogThermalMode = 0x00120075;      // ROG / TUF fallback: 0=Balanced, 1=Turbo, 2=Silent, 3=Full-Speed

    // Dual-Fan RPM Sensors (returns value in 100-RPM steps, e.g. 24 => 2400 RPM)
    public const uint CpuFanRpm = 0x00110013;
    public const uint AuxFanRpm = 0x00110014;
    public const uint MidFanRpm = 0x00110031;

    // Fan Speed Range & Custom 8-Point Curves
    public const uint DevsCpuFanRange = 0x00110022;
    public const uint DevsAuxFanRange = 0x00110023;
    public const uint DevsCpuFanCurve = 0x00110024;     // 16 bytes: [8 temps °C, 8 duty %]
    public const uint DevsAuxFanCurve = 0x00110025;     // 16 bytes: [8 temps °C, 8 duty %]
    public const uint DevsCpuFanFloor = 0x00110026;
    public const uint DevsAuxFanFloor = 0x00110027;
    public const uint FanHysteresis = 0x00110034;       // 2026 ASUS models: spin-up & spin-down lag

    // Thermal Sensors
    public const uint TempCpu = 0x00120094;
    public const uint TempAux = 0x00120097;

    // CPU Power Limits (Watts) & Intel Core Config
    public const uint PptSpptPl2 = 0x001200A0;          // sPPT / PL2 short-boost power limit (W)
    public const uint PptSplPl1 = 0x001200A3;           // SPL / PL1 sustained power limit (W)
    public const uint PptFppt = 0x001200C1;             // fPPT fast-boost power limit (W)
    public const uint CpuTempLimit = 0x0012009E;        // CPU Thermal Target (°C)
    public const uint IntelCoresConfig = 0x001200D2;    // 0x0[E]0[P]
    public const uint IntelCoresMax = 0x001200D3;
    public const uint IntelCoresMin = 0x001200D4;

    // Power & Battery
    public const uint BatteryChargeLimit = 0x00120057;  // Charge cap % (40..100)
    public const uint BatteryDischargeRate = 0x0012005A;
    public const uint ChargerMode = 0x0012006C;

    // Display & Keyboard Convenience (diagnostic reference)
    public const uint KeyboardBacklight = 0x00050021;
    public const uint FnLock = 0x00100023;
    public const uint BootSound = 0x00130022;
    public const uint ScreenHdrControl = 0x00050071;

    /// <summary>
    /// Known ASUS endpoint catalog used by the UX5406AA Diagnostic Scanner to label probed IDs.
    /// </summary>
    public static readonly IReadOnlyDictionary<uint, (string Name, string Category)> KnownEndpoints =
        new Dictionary<uint, (string, string)>
        {
            [VivoBookThermalMode] = ("Zenbook/VivoBook Thermal Mode", "Thermal"),
            [RogThermalMode] = ("ASUS Throttle Thermal Policy", "Thermal"),
            [CpuFanRpm] = ("Primary CPU Fan Speed (x100 RPM)", "Fans"),
            [AuxFanRpm] = ("Secondary Fan Speed (x100 RPM)", "Fans"),
            [MidFanRpm] = ("Mid Fan Speed (x100 RPM)", "Fans"),
            [DevsCpuFanRange] = ("Primary Fan Min/Max Range", "Fans"),
            [DevsAuxFanRange] = ("Secondary Fan Min/Max Range", "Fans"),
            [DevsCpuFanCurve] = ("Primary Fan 8-Point Curve", "Fans"),
            [DevsAuxFanCurve] = ("Secondary Fan 8-Point Curve", "Fans"),
            [DevsCpuFanFloor] = ("Primary Fan Firmware Floor", "Fans"),
            [DevsAuxFanFloor] = ("Secondary Fan Firmware Floor", "Fans"),
            [FanHysteresis] = ("2026 Fan Hysteresis (Up/Down)", "Fans"),
            [TempCpu] = ("ACPI CPU Temperature (°C)", "Sensors"),
            [TempAux] = ("ACPI Secondary/iGPU Temp (°C)", "Sensors"),
            [PptSplPl1] = ("CPU Sustained Power Limit SPL / PL1 (W)", "CPU Power"),
            [PptSpptPl2] = ("CPU Slow Boost Limit sPPT / PL2 (W)", "CPU Power"),
            [PptFppt] = ("CPU Fast Boost Limit fPPT (W)", "CPU Power"),
            [CpuTempLimit] = ("CPU Temperature Target (°C)", "CPU Power"),
            [IntelCoresConfig] = ("Intel P/E Core Configuration", "CPU Power"),
            [IntelCoresMax] = ("Intel Max P/E Cores", "CPU Power"),
            [IntelCoresMin] = ("Intel Min P/E Cores", "CPU Power"),
            [BatteryChargeLimit] = ("Battery Health Charge Limit (%)", "Battery"),
            [BatteryDischargeRate] = ("Battery Discharge Rate (ACPI)", "Battery"),
            [ChargerMode] = ("Charger Mode (AC/USB-PD)", "Battery"),
            [KeyboardBacklight] = ("Keyboard Backlight Level", "System"),
            [FnLock] = ("Fn-Lock Toggle", "System"),
            [BootSound] = ("POST Boot Sound", "System"),
            [ScreenHdrControl] = ("OLED HDR Control", "Display"),
        };
}
