using Xunit;
using ZenControlS14.Core.Models;
using ZenControlS14.Core.Services;

namespace ZenControlS14.Core.Tests;

public sealed class BatteryCoolingAdvisorTests
{
    [Fact]
    public void Evaluate_UnpluggedAndHot_RecommendsWhisperEfficiencyBoostAndAirflow()
    {
        var config = new AppConfig
        {
            ActiveMode = ThermalMode.Performance,
            AutoSwitchOnPowerChange = false
        };
        var snap = new TelemetrySnapshot
        {
            OnAcPower = false,
            CpuTempC = 78.0,
            CpuClockMhz = 4300,
            CpuPackageWatts = 24.5,
            BatteryRateWatts = -26.0,
            ActiveWindowsPowerMode = "Best Performance",
            ActiveCpuBoost = CpuBoostMode.Aggressive
        };

        var advice = BatteryCoolingAdvisor.Evaluate(snap, config);

        Assert.True(advice.IsUnplugged);
        Assert.Equal(CoolingAdviceSeverity.Hot, advice.Level);
        Assert.True(advice.CanApplyCoolPreset);
        Assert.True(advice.NeedsAutoSwitchSetup);
        Assert.Contains(advice.Tips, t => t.Title.Contains("Whisper", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(advice.Tips, t => t.Title.Contains("Best Power Efficiency", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(advice.Tips, t => t.Title.Contains("Turbo Boost", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(advice.Tips, t => t.Title.Contains("Power Draw", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(advice.Tips, t => t.Title.Contains("Airflow", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Evaluate_UnpluggedAndCoolWithOptimalSettings_ReportsOptimal()
    {
        var config = new AppConfig
        {
            ActiveMode = ThermalMode.Whisper,
            AutoSwitchOnPowerChange = true,
            BatteryPowerMode = ThermalMode.Whisper
        };
        config.CpuProfiles[ThermalMode.Whisper] = BatteryCoolingAdvisor.CreateCoolBatteryCpuPreset();

        var snap = new TelemetrySnapshot
        {
            OnAcPower = false,
            CpuTempC = 44.0,
            CpuClockMhz = 1800,
            CpuPackageWatts = 5.2,
            BatteryRateWatts = -7.8,
            ActiveWindowsPowerMode = "Best Power Efficiency",
            ActiveCpuBoost = CpuBoostMode.Disabled
        };

        var advice = BatteryCoolingAdvisor.Evaluate(snap, config);

        Assert.True(advice.IsUnplugged);
        Assert.Equal(CoolingAdviceSeverity.Optimal, advice.Level);
        Assert.False(advice.CanApplyCoolPreset);
        Assert.False(advice.NeedsAutoSwitchSetup);
        Assert.Contains(advice.Tips, t => t.Severity == CoolingAdviceSeverity.Optimal);
    }

    [Fact]
    public void Evaluate_PluggedInWithoutAutoSwitch_ShowsReadinessTip()
    {
        var config = new AppConfig
        {
            ActiveMode = ThermalMode.Standard,
            AutoSwitchOnPowerChange = false
        };
        var snap = new TelemetrySnapshot
        {
            OnAcPower = true,
            CpuTempC = 52.0,
            ActiveWindowsPowerMode = "Balanced"
        };

        var advice = BatteryCoolingAdvisor.Evaluate(snap, config);

        Assert.False(advice.IsUnplugged);
        Assert.Equal(CoolingAdviceSeverity.Info, advice.Level);
        Assert.True(advice.NeedsAutoSwitchSetup);
        Assert.Contains(advice.Tips, t => t.Title.Contains("Auto-Switch", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CreateCoolBatteryCpuPreset_ProducesCoolPantherLakeBounds()
    {
        var preset = BatteryCoolingAdvisor.CreateCoolBatteryCpuPreset();

        Assert.Equal(Ux5406AaHardwareSpecs.WinPowerModeEfficiency, preset.WindowsPowerModeGuid);
        Assert.True(preset.OverrideCpuBoost);
        Assert.Equal(CpuBoostMode.Disabled, preset.CpuBoost);
        Assert.True(preset.OverrideEpp);
        Assert.Equal(85, preset.EnergyPerformancePreference);
        Assert.True(preset.OverrideMaxFrequency);
        Assert.Equal(2800, preset.MaxFrequencyMhz);
    }
}
