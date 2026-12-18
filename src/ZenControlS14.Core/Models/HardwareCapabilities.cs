namespace ZenControlS14.Core.Models;

/// <summary>
/// Result of probing the ASUS Zenbook S 14 (UX5406AA) ATKACPI firmware endpoints at startup.
/// </summary>
public sealed class HardwareCapabilities
{
    public bool AcpiConnected { get; set; }
    public bool IsSimulated { get; set; }
    public string SystemModel { get; set; } = "Unknown";
    public string ProcessorName { get; set; } = "Unknown";
    public string BiosVersion { get; set; } = "Unknown";

    public bool SupportsVivoThermalMode { get; set; }     // 0x00110019 (Zenbook/Vivobook)
    public bool SupportsRogThermalMode { get; set; }      // 0x00120075 (ROG fallback)
    public bool SupportsPrimaryFanRpm { get; set; }       // 0x00110013
    public bool SupportsSecondaryFanRpm { get; set; }     // 0x00110014
    public bool SupportsCustomCpuFanCurve { get; set; }   // 0x00110024
    public bool SupportsCustomAuxFanCurve { get; set; }   // 0x00110025
    public bool SupportsFanRangeControl { get; set; }     // 0x00110022
    public bool SupportsFanHysteresis { get; set; }       // 0x00110034 (2026 models)
    public bool SupportsAcpiCpuTemp { get; set; }         // 0x00120094
    public bool SupportsBatteryLimit { get; set; }        // 0x00120057
    public bool SupportsAcpiPl1 { get; set; }             // 0x001200A3 (SPL)
    public bool SupportsAcpiPl2 { get; set; }             // 0x001200A0 (sPPT)
    public bool SupportsAcpiFppt { get; set; }            // 0x001200C1 (fPPT)
    public bool SupportsIntelCoreConfig { get; set; }     // 0x001200D2

    // Extended Fan RPM Diagnostics
    public bool SupportsMidFanRpm { get; set; }
    public bool SupportsEcHid { get; set; }
    public string EcHidStatus { get; set; } = "Not probed";
    public bool SupportsAsusWinIo { get; set; }
    public string? AsusWinIoPath { get; set; }
    public string? AsusWinIoVersion { get; set; }
    public int AsusWinIoFanCount { get; set; }
    public string ExternalSensorStatus { get; set; } = "Not probed";
    public string FanSensorSource { get; set; } = "Probing...";
    public bool IsAdministrator { get; set; }
    public int RawAcpiFan1 { get; set; } = -1;
    public int RawAcpiFan2 { get; set; } = -1;
    public uint RawAcpiFan1UInt { get; set; }
    public uint RawAcpiFan2UInt { get; set; }
    public uint RawAcpiMidFanUInt { get; set; }

    public string ActiveModeEndpointName =>
        SupportsVivoThermalMode ? "Zenbook / VivoBook (0x00110019)" :
        SupportsRogThermalMode ? "ASUS Thermal Policy (0x00120075)" :
        "Unavailable (Windows Power Only)";
}

/// <summary>
/// Single row produced by the UX5406AA ATKACPI diagnostic scanner.
/// </summary>
public sealed record AcpiScanEntry(
    uint DeviceId,
    string KnownName,
    string Category,
    int? ScalarValue,
    byte[] RawBuffer,
    string DecodedSummary);
