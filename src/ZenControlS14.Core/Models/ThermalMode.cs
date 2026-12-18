namespace ZenControlS14.Core.Models;

/// <summary>
/// Thermal / acoustic operating modes for the ASUS Zenbook S 14 (UX5406AA).
/// </summary>
public enum ThermalMode
{
    Whisper = 0,
    Standard = 1,
    Performance = 2,
    FullSpeed = 3
}

/// <summary>
/// Dual-fan channels present on the Zenbook S 14 UX5406AA vapor-chamber cooling module.
/// </summary>
public enum FanChannel
{
    PrimaryCpu = 0,
    SecondaryAux = 1
}

/// <summary>
/// Metadata and reference specifications for each UX5406AA thermal mode.
/// </summary>
public sealed record ThermalModeSpec(
    ThermalMode Mode,
    string Name,
    string Subtitle,
    int TypicalSustainedWatts,
    int TypicalNoiseDb,
    string RecommendedWindowsPowerModeGuid);

public static class Ux5406AaHardwareSpecs
{
    public const string TargetModel = "Zenbook S14 UX5406AA";
    public const string PlatformName = "Intel Core Ultra Series 3 (Panther Lake)";
    public const int StockSustainedPl1Watts = 28;
    public const int StockShortBurstPl2Watts = 57;
    public const int SafeMinPl1Watts = 8;
    public const int SafeMaxPl1Watts = 35;
    public const int SafeMinPl2Watts = 15;
    public const int SafeMaxPl2Watts = 65;

    public const string WinPowerModeEfficiency = "961cc777-2547-4f9d-8174-7d86181b8a7a";
    public const string WinPowerModeBalanced = "00000000-0000-0000-0000-000000000000";
    public const string WinPowerModePerformance = "ded574b5-45a0-4f42-8737-46345c09c238";

    public static readonly IReadOnlyDictionary<ThermalMode, ThermalModeSpec> Modes =
        new Dictionary<ThermalMode, ThermalModeSpec>
        {
            [ThermalMode.Whisper] = new(
                ThermalMode.Whisper,
                "Whisper",
                "~12 W sustained · <28 dBA · Max battery",
                12, 25, WinPowerModeEfficiency),
            [ThermalMode.Standard] = new(
                ThermalMode.Standard,
                "Standard",
                "~17 W sustained · ~35 dBA · Daily balance",
                17, 35, WinPowerModeBalanced),
            [ThermalMode.Performance] = new(
                ThermalMode.Performance,
                "Performance",
                "~28 W sustained · ~45 dBA · Heavy load",
                28, 45, WinPowerModePerformance),
            [ThermalMode.FullSpeed] = new(
                ThermalMode.FullSpeed,
                "Full-Speed",
                "Max airflow · Unthrottled sustained cooling",
                28, 49, WinPowerModePerformance),
        };
}
