namespace ZenControlS14.Core.Models;

/// <summary>
/// Windows Processor Performance Boost Mode values (GUID be337238-0d82-4146-a960-4f3749d470c7).
/// </summary>
public enum CpuBoostMode
{
    Disabled = 0,
    Enabled = 1,
    Aggressive = 2,
    EfficientEnabled = 3,
    EfficientAggressive = 4,
    AggressiveAtGuaranteed = 5,
    EfficientAggressiveAtGuaranteed = 6
}

/// <summary>
/// Per-profile CPU tuning settings applied via Windows Power APIs and (if supported by BIOS) ASUS ATKACPI.
/// </summary>
public sealed class CpuSettings
{
    public string WindowsPowerModeGuid { get; set; } = Ux5406AaHardwareSpecs.WinPowerModeBalanced;

    public bool OverrideCpuBoost { get; set; } = false;
    public CpuBoostMode CpuBoost { get; set; } = CpuBoostMode.EfficientAggressive;

    /// <summary>
    /// Intel HWP Energy Performance Preference (0 = max performance, 100 = max battery/quiet).
    /// </summary>
    public bool OverrideEpp { get; set; } = false;
    public int EnergyPerformancePreference { get; set; } = 50;

    /// <summary>
    /// Windows Processor Power Management max state (5..100%).
    /// </summary>
    public bool OverrideProcessorState { get; set; } = false;
    public int MinProcessorStatePercent { get; set; } = 5;
    public int MaxProcessorStatePercent { get; set; } = 100;

    /// <summary>
    /// Windows Max Processor Frequency cap in MHz (0 = Unlimited).
    /// </summary>
    public bool OverrideMaxFrequency { get; set; } = false;
    public int MaxFrequencyMhz { get; set; } = 0;

    /// <summary>
    /// Optional ASUS ACPI power limits (SPL = PL1 sustained, sPPT = PL2 boost) if supported by UX5406AA BIOS.
    /// </summary>
    public bool ApplyAcpiPowerLimits { get; set; } = false;
    public int Pl1SustainedWatts { get; set; } = Ux5406AaHardwareSpecs.StockSustainedPl1Watts;
    public int Pl2ShortBurstWatts { get; set; } = Ux5406AaHardwareSpecs.StockShortBurstPl2Watts;

    public CpuSettings Clone() => (CpuSettings)MemberwiseClone();

    public static CpuSettings CreateDefaultFor(ThermalMode mode) => mode switch
    {
        ThermalMode.Whisper => new CpuSettings
        {
            WindowsPowerModeGuid = Ux5406AaHardwareSpecs.WinPowerModeEfficiency,
            OverrideCpuBoost = false,
            CpuBoost = CpuBoostMode.Disabled,
            EnergyPerformancePreference = 85,
            MaxProcessorStatePercent = 85,
            Pl1SustainedWatts = 12,
            Pl2ShortBurstWatts = 24
        },
        ThermalMode.Standard => new CpuSettings
        {
            WindowsPowerModeGuid = Ux5406AaHardwareSpecs.WinPowerModeBalanced,
            OverrideCpuBoost = false,
            CpuBoost = CpuBoostMode.EfficientAggressive,
            EnergyPerformancePreference = 50,
            MaxProcessorStatePercent = 100,
            Pl1SustainedWatts = 17,
            Pl2ShortBurstWatts = 40
        },
        ThermalMode.Performance => new CpuSettings
        {
            WindowsPowerModeGuid = Ux5406AaHardwareSpecs.WinPowerModePerformance,
            OverrideCpuBoost = false,
            CpuBoost = CpuBoostMode.Aggressive,
            EnergyPerformancePreference = 15,
            MaxProcessorStatePercent = 100,
            Pl1SustainedWatts = 28,
            Pl2ShortBurstWatts = 57
        },
        ThermalMode.FullSpeed => new CpuSettings
        {
            WindowsPowerModeGuid = Ux5406AaHardwareSpecs.WinPowerModePerformance,
            OverrideCpuBoost = false,
            CpuBoost = CpuBoostMode.Aggressive,
            EnergyPerformancePreference = 0,
            MaxProcessorStatePercent = 100,
            Pl1SustainedWatts = 32,
            Pl2ShortBurstWatts = 57
        },
        _ => new CpuSettings()
    };
}
