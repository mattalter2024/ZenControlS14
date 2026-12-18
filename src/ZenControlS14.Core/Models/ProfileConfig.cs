namespace ZenControlS14.Core.Models;

/// <summary>
/// Fan curve & hysteresis tuning stored per thermal profile.
/// </summary>
public sealed class FanProfileSettings
{
    public bool ApplyCustomCurves { get; set; } = false;
    public bool LinkDualFans { get; set; } = true;
    public FanCurve PrimaryFanCurve { get; set; } = FanCurve.CreateBalancedDefault();
    public FanCurve SecondaryFanCurve { get; set; } = FanCurve.CreateBalancedDefault();

    /// <summary>
    /// 2026 ASUS firmware fan hysteresis (0x00110034): spin-up and spin-down lag (0..10 seconds/steps).
    /// </summary>
    public bool ApplyHysteresis { get; set; } = false;
    public int HysteresisUp { get; set; } = 3;
    public int HysteresisDown { get; set; } = 6;

    public static FanProfileSettings CreateDefaultFor(ThermalMode mode) => mode switch
    {
        ThermalMode.Whisper => new FanProfileSettings
        {
            PrimaryFanCurve = FanCurve.CreateWhisperDefault(),
            SecondaryFanCurve = FanCurve.CreateWhisperDefault(),
            HysteresisUp = 5,
            HysteresisDown = 8
        },
        ThermalMode.Standard => new FanProfileSettings
        {
            PrimaryFanCurve = FanCurve.CreateBalancedDefault(),
            SecondaryFanCurve = FanCurve.CreateBalancedDefault(),
            HysteresisUp = 3,
            HysteresisDown = 6
        },
        ThermalMode.Performance => new FanProfileSettings
        {
            PrimaryFanCurve = FanCurve.CreateCoolDefault(),
            SecondaryFanCurve = FanCurve.CreateCoolDefault(),
            HysteresisUp = 2,
            HysteresisDown = 5
        },
        ThermalMode.FullSpeed => new FanProfileSettings
        {
            PrimaryFanCurve = FanCurve.CreateMaxAirflowDefault(),
            SecondaryFanCurve = FanCurve.CreateMaxAirflowDefault(),
            HysteresisUp = 1,
            HysteresisDown = 4
        },
        _ => new FanProfileSettings()
    };
}

/// <summary>
/// Software-assisted dynamic thermal mode steering (fallback when BIOS locks 0x00110024 curves).
/// Automatically steps between Whisper -> Standard -> Performance -> FullSpeed with hysteresis.
/// </summary>
public sealed class SmartModeFallbackConfig
{
    public bool Enabled { get; set; } = false;
    public int StandardEntryTempC { get; set; } = 58;
    public int PerformanceEntryTempC { get; set; } = 74;
    public int FullSpeedEntryTempC { get; set; } = 86;
    public int HysteresisDeltaC { get; set; } = 6;
    public int MinDwellSeconds { get; set; } = 8;
}

/// <summary>
/// UI color theme preference persisted in config.json.
/// </summary>
public enum AppThemeMode
{
    Light = 0,
    Dark = 1,
    System = 2
}

/// <summary>
/// Full persisted configuration for ZenControl S14.
/// </summary>
public sealed class AppConfig
{
    public ThermalMode ActiveMode { get; set; } = ThermalMode.Standard;
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.Light;

    // AC / Battery automatic switching
    public bool AutoSwitchOnPowerChange { get; set; } = true;
    public ThermalMode AcPowerMode { get; set; } = ThermalMode.Standard;
    public ThermalMode BatteryPowerMode { get; set; } = ThermalMode.Whisper;

    // Battery longevity cap (ASUS 0x00120057: 60 / 80 / 100%)
    public int BatteryChargeLimitPercent { get; set; } = 80;

    // Startup & UI behavior
    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimizedToTray { get; set; } = false;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public int TelemetryIntervalMs { get; set; } = 1500;

    public SmartModeFallbackConfig SmartFallback { get; set; } = new();

    public Dictionary<ThermalMode, FanProfileSettings> FanProfiles { get; set; } = new()
    {
        [ThermalMode.Whisper] = FanProfileSettings.CreateDefaultFor(ThermalMode.Whisper),
        [ThermalMode.Standard] = FanProfileSettings.CreateDefaultFor(ThermalMode.Standard),
        [ThermalMode.Performance] = FanProfileSettings.CreateDefaultFor(ThermalMode.Performance),
        [ThermalMode.FullSpeed] = FanProfileSettings.CreateDefaultFor(ThermalMode.FullSpeed),
    };

    public Dictionary<ThermalMode, CpuSettings> CpuProfiles { get; set; } = new()
    {
        [ThermalMode.Whisper] = CpuSettings.CreateDefaultFor(ThermalMode.Whisper),
        [ThermalMode.Standard] = CpuSettings.CreateDefaultFor(ThermalMode.Standard),
        [ThermalMode.Performance] = CpuSettings.CreateDefaultFor(ThermalMode.Performance),
        [ThermalMode.FullSpeed] = CpuSettings.CreateDefaultFor(ThermalMode.FullSpeed),
    };

    public FanProfileSettings GetFanProfile(ThermalMode mode)
    {
        if (!FanProfiles.TryGetValue(mode, out var profile))
        {
            profile = FanProfileSettings.CreateDefaultFor(mode);
            FanProfiles[mode] = profile;
        }
        return profile;
    }

    public CpuSettings GetCpuProfile(ThermalMode mode)
    {
        if (!CpuProfiles.TryGetValue(mode, out var profile))
        {
            profile = CpuSettings.CreateDefaultFor(mode);
            CpuProfiles[mode] = profile;
        }
        return profile;
    }
}
