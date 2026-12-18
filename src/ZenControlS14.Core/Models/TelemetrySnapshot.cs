namespace ZenControlS14.Core.Models;

/// <summary>
/// Live telemetry snapshot collected from ASUS ATKACPI, Windows EMI RAPL, and Power APIs.
/// </summary>
public sealed record TelemetrySnapshot
{
    public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;

    public double? CpuTempC { get; init; }
    public double? SecondaryTempC { get; init; }

    public int? PrimaryFanRpm { get; init; }
    public int? SecondaryFanRpm { get; init; }

    public double? CpuUsagePercent { get; init; }
    public int? CpuClockMhz { get; init; }
    public double? CpuPackageWatts { get; init; }

    public bool OnAcPower { get; init; }
    public int? BatteryPercent { get; init; }
    public double? BatteryRateWatts { get; init; } // positive = charging, negative = discharging
    public bool IsCharging { get; init; }

    public string? ActiveWindowsPowerMode { get; init; }
    public CpuBoostMode? ActiveCpuBoost { get; init; }
    public string? FanSensorSource { get; init; }
    public bool IsSimulated { get; init; }
}
