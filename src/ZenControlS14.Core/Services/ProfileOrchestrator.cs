using ZenControlS14.Core.Hardware;
using ZenControlS14.Core.Models;

namespace ZenControlS14.Core.Services;

public sealed record PowerPlanInfo(Guid Guid, string Name, bool IsActive);

/// <summary>
/// Abstracts Windows Power Plan, Power Mode Overlay, CPU Boost, EPP, and Processor State/Frequency writes.
/// </summary>
public interface IWindowsPowerController
{
    void ApplyCpuSettings(CpuSettings settings);
    (bool Success, string Detail) SetWindowsPowerModeOverlay(string overlayGuid);
    IReadOnlyList<PowerPlanInfo> GetAvailablePowerPlans();
    PowerPlanInfo GetActivePowerPlan();
    (bool Success, string Detail) SetActivePowerPlan(Guid schemeGuid);
    string GetActivePowerModeGuid();
    CpuBoostMode? GetCpuBoostMode();
    int? GetMaxProcessorStatePercent();
    int? GetEnergyPerformancePreference();
    int? GetMaxProcessorFrequencyMhz();
    void SetStartWithWindows(bool enabled, string executablePath);
}

public sealed record ApplyProfileResult(
    ThermalMode AppliedMode,
    bool ModeWriteOk,
    bool FanCurvesApplied,
    bool FanCurvesUsedRangeFallback,
    bool HysteresisApplied,
    bool PowerLimitsApplied,
    IReadOnlyList<string> LogLines);

/// <summary>
/// Applies a Zenbook S 14 thermal + CPU + fan profile in ASUS's required firmware settling order:
/// 1. Windows Power Mode + CPU policy (immediate)
/// 2. Firmware Thermal Mode ID write (resets EC custom overrides)
/// 3. Settling pause -> Custom 8-point dual-fan curves + 2026 hysteresis
/// 4. Settling pause -> Optional ACPI PL1/PL2 power limits
/// </summary>
public sealed class ProfileOrchestrator
{
    private readonly AsusAcpiProtocol _acpi;
    private readonly IWindowsPowerController _windowsPower;
    private readonly int _curveSettleDelayMs;
    private readonly int _powerSettleDelayMs;

    public ProfileOrchestrator(
        AsusAcpiProtocol acpi,
        IWindowsPowerController windowsPower,
        int curveSettleDelayMs = 150,
        int powerSettleDelayMs = 600)
    {
        _acpi = acpi;
        _windowsPower = windowsPower;
        _curveSettleDelayMs = curveSettleDelayMs;
        _powerSettleDelayMs = powerSettleDelayMs;
    }

    public async Task<ApplyProfileResult> ApplyProfileAsync(
        ThermalMode mode,
        AppConfig config,
        HardwareCapabilities capabilities,
        CancellationToken cancellationToken = default)
    {
        var logs = new List<string>();
        var cpuSettings = config.GetCpuProfile(mode);
        var fanSettings = config.GetFanProfile(mode);

        // Layer 1: Windows Power Mode overlay + CPU boost / EPP / state / frequency cap
        try
        {
            _windowsPower.ApplyCpuSettings(cpuSettings);
            logs.Add($"Windows CPU profile applied (PowerMode={cpuSettings.WindowsPowerModeGuid})");
        }
        catch (Exception ex)
        {
            logs.Add($"Windows CPU profile warning: {ex.Message}");
        }

        // Layer 2: ASUS Firmware Thermal Mode ID (resets firmware curves/limits to preset defaults)
        var (modeOk, modeDetail) = _acpi.SetThermalMode(mode);
        logs.Add(modeDetail);

        bool curvesOk = false;
        bool rangeFallback = false;
        bool hysteresisOk = false;
        bool powerOk = false;

        // Layer 3: Custom dual-fan curves & 2026 hysteresis (after settling pause)
        if (fanSettings.ApplyCustomCurves || fanSettings.ApplyHysteresis)
        {
            if (_curveSettleDelayMs > 0)
                await Task.Delay(_curveSettleDelayMs, cancellationToken);

            if (fanSettings.ApplyCustomCurves)
            {
                var c1 = _acpi.SetFanCurve(FanChannel.PrimaryCpu, fanSettings.PrimaryFanCurve);
                logs.Add(c1.Detail);

                var auxCurve = fanSettings.LinkDualFans
                    ? fanSettings.PrimaryFanCurve
                    : fanSettings.SecondaryFanCurve;
                var c2 = _acpi.SetFanCurve(FanChannel.SecondaryAux, auxCurve);
                logs.Add(c2.Detail);

                curvesOk = c1.Success || c2.Success;
                rangeFallback = c1.UsedRangeFallback || c2.UsedRangeFallback;
            }

            if (fanSettings.ApplyHysteresis && capabilities.SupportsFanHysteresis)
            {
                hysteresisOk = _acpi.SetFanHysteresis(fanSettings.HysteresisUp, fanSettings.HysteresisDown);
                logs.Add(hysteresisOk
                    ? $"Fan hysteresis set: Up={fanSettings.HysteresisUp}, Down={fanSettings.HysteresisDown}"
                    : "Fan hysteresis write was ignored by firmware");
            }
        }

        // Layer 4: Optional ASUS ACPI PL1 (SPL) / PL2 (sPPT) wattage overrides
        if (cpuSettings.ApplyAcpiPowerLimits && (capabilities.SupportsAcpiPl1 || capabilities.SupportsAcpiPl2))
        {
            if (_powerSettleDelayMs > 0)
                await Task.Delay(_powerSettleDelayMs, cancellationToken);

            var (pl1Ok, pl2Ok) = _acpi.SetCpuPowerLimits(cpuSettings.Pl1SustainedWatts, cpuSettings.Pl2ShortBurstWatts);
            powerOk = pl1Ok || pl2Ok;
            logs.Add($"ACPI Power Limits: PL1={cpuSettings.Pl1SustainedWatts}W ({(pl1Ok ? "OK" : "ignored")}), PL2={cpuSettings.Pl2ShortBurstWatts}W ({(pl2Ok ? "OK" : "ignored")})");
        }

        return new ApplyProfileResult(mode, modeOk, curvesOk, rangeFallback, hysteresisOk, powerOk, logs);
    }
}
