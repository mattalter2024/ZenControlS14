using Xunit;
using ZenControlS14.Core.Hardware;
using ZenControlS14.Core.Models;
using ZenControlS14.Core.Services;

namespace ZenControlS14.Core.Tests;

public sealed class FanCurveAndControllerTests
{
    [Fact]
    public void FanCurve_NormalizesAndRoundTrips16Bytes()
    {
        var curve = new FanCurve([
            new(90, 80), new(30, 0), new(40, 20), new(50, 15), // out of order + non-monotonic duty
            new(60, 40), new(70, 55), new(80, 70), new(95, 100)
        ]);

        byte[] raw = curve.ToAcpiBytes();
        Assert.Equal(16, raw.Length);

        for (int i = 1; i < 8; i++)
        {
            Assert.True(raw[i] > raw[i - 1], "Temperatures must strictly increase");
            Assert.True(raw[i + 8] >= raw[i + 7], "Fan duty must be monotonically non-decreasing");
        }

        var parsed = FanCurve.FromAcpiBytes(raw);
        Assert.NotNull(parsed);
        Assert.Equal(raw, parsed!.ToAcpiBytes());
    }

    [Fact]
    public void FanCurve_EvaluatesLinearInterpolation()
    {
        var curve = FanCurve.CreateBalancedDefault();
        Assert.Equal(0, curve.EvaluateDuty(25));
        Assert.Equal(95, curve.EvaluateDuty(100));
        double mid = curve.EvaluateDuty(50); // midpoint between (45,12) and (55,22) => 17
        Assert.Equal(17.0, mid, precision: 2);
    }

    [Fact]
    public void SmartFanController_RespectsHysteresisAndDwellTime()
    {
        var ctrl = new SmartFanController();
        var cfg = new SmartModeFallbackConfig
        {
            Enabled = true,
            StandardEntryTempC = 60,
            PerformanceEntryTempC = 75,
            FullSpeedEntryTempC = 88,
            HysteresisDeltaC = 6,
            MinDwellSeconds = 10
        };

        var t0 = new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc);
        ctrl.SyncExternalMode(ThermalMode.Whisper, t0);

        // Inside dwell time -> should not switch yet
        Assert.Null(ctrl.Evaluate(78, cfg, t0.AddSeconds(5)));

        // After dwell time -> jumps up to Performance
        Assert.Equal(ThermalMode.Performance, ctrl.Evaluate(78, cfg, t0.AddSeconds(12)));

        // Drops to 72°C (within hysteresis band 75 - 6 = 69) -> holds Performance
        Assert.Null(ctrl.Evaluate(72, cfg, t0.AddSeconds(25)));

        // Drops to 68°C (below 69°C) -> steps down to Standard
        Assert.Equal(ThermalMode.Standard, ctrl.Evaluate(68, cfg, t0.AddSeconds(30)));
    }

    private sealed class StubPowerController : IWindowsPowerController
    {
        public List<CpuSettings> Applied { get; } = new();
        public void ApplyCpuSettings(CpuSettings settings) => Applied.Add(settings);
        public (bool Success, string Detail) SetWindowsPowerModeOverlay(string overlayGuid) => (true, "OK");
        public IReadOnlyList<PowerPlanInfo> GetAvailablePowerPlans() => [GetActivePowerPlan()];
        public PowerPlanInfo GetActivePowerPlan() => new(new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"), "Balanced", true);
        public (bool Success, string Detail) SetActivePowerPlan(Guid schemeGuid) => (true, "OK");
        public string GetActivePowerModeGuid() => Ux5406AaHardwareSpecs.WinPowerModeBalanced;
        public CpuBoostMode? GetCpuBoostMode() => CpuBoostMode.EfficientAggressive;
        public int? GetMaxProcessorStatePercent() => 100;
        public int? GetEnergyPerformancePreference() => 50;
        public int? GetMaxProcessorFrequencyMhz() => 0;
        public void SetStartWithWindows(bool enabled, string executablePath) { }
    }

    [Fact]
    public async Task ProfileOrchestrator_AppliesAllLayersCleanly()
    {
        using var acpi = new AsusAcpiProtocol(new SimulatedAcpiTransport());
        var power = new StubPowerController();
        var caps = acpi.ProbeCapabilities("Zenbook S14 UX5406AA", "Core Ultra 9 386H", "304");
        var cfg = new AppConfig();
        cfg.GetFanProfile(ThermalMode.Performance).ApplyCustomCurves = true;
        cfg.GetFanProfile(ThermalMode.Performance).ApplyHysteresis = true;
        cfg.GetCpuProfile(ThermalMode.Performance).ApplyAcpiPowerLimits = true;

        var orch = new ProfileOrchestrator(acpi, power, curveSettleDelayMs: 0, powerSettleDelayMs: 0);
        var res = await orch.ApplyProfileAsync(ThermalMode.Performance, cfg, caps);

        Assert.True(res.ModeWriteOk);
        Assert.True(res.FanCurvesApplied);
        Assert.True(res.HysteresisApplied);
        Assert.True(res.PowerLimitsApplied);
        Assert.Single(power.Applied);
        Assert.Equal(ThermalMode.Performance, acpi.GetThermalMode());
    }
}
