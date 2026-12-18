using ZenControlS14.Core.Models;

namespace ZenControlS14.Core.Services;

public enum CoolingAdviceSeverity
{
    Info = 0,
    Optimal = 1,
    Warm = 2,
    Hot = 3
}

public sealed record CoolingTip(
    string Title,
    string Detail,
    CoolingAdviceSeverity Severity);

public sealed record BatteryCoolingAdvice(
    CoolingAdviceSeverity Level,
    string BadgeText,
    string Summary,
    bool IsUnplugged,
    bool CanApplyCoolPreset,
    bool NeedsAutoSwitchSetup,
    IReadOnlyList<CoolingTip> Tips);

/// <summary>
/// Live thermal advisor for ASUS Zenbook S 14 (UX5406AA) that analyzes real-time CPU temp,
/// battery wattage draw, clock speed, thermal mode, and Windows power settings to suggest
/// targeted, actionable ways to stay cool while unplugged.
/// </summary>
public static class BatteryCoolingAdvisor
{
    public static BatteryCoolingAdvice Evaluate(
        TelemetrySnapshot snap,
        AppConfig config)
    {
        var tips = new List<CoolingTip>();
        bool unplugged = !snap.OnAcPower;
        double? tempC = snap.CpuTempC;
        double dischargeW = snap.BatteryRateWatts.HasValue && snap.BatteryRateWatts.Value < 0
            ? Math.Abs(snap.BatteryRateWatts.Value)
            : 0;
        double? cpuW = snap.CpuPackageWatts;
        int? clockMhz = snap.CpuClockMhz;

        var activeCpuProfile = config.GetCpuProfile(config.ActiveMode);
        var whisperProfile = config.GetCpuProfile(ThermalMode.Whisper);

        bool inWhisper = config.ActiveMode == ThermalMode.Whisper;
        bool inEfficiencyOverlay = string.Equals(
            snap.ActiveWindowsPowerMode,
            "Best Power Efficiency",
            StringComparison.OrdinalIgnoreCase);
        bool boostDisabled = snap.ActiveCpuBoost == CpuBoostMode.Disabled
                             || (activeCpuProfile.OverrideCpuBoost && activeCpuProfile.CpuBoost == CpuBoostMode.Disabled);
        bool freqCapped = activeCpuProfile.OverrideMaxFrequency
                          && activeCpuProfile.MaxFrequencyMhz is > 0 and <= 3200;
        bool autoWhisperReady = config.AutoSwitchOnPowerChange && config.BatteryPowerMode == ThermalMode.Whisper;

        if (!unplugged)
        {
            // Plugged-in readiness check so the laptop is prepared before unplugging
            if (!autoWhisperReady)
            {
                tips.Add(new CoolingTip(
                    "Enable Auto-Switch to Whisper on Battery",
                    "Currently unplugging won't automatically drop to Whisper (~12 W). Turn on Auto-Whisper so your UX5406AA cools down the moment you disconnect USB-C PD.",
                    CoolingAdviceSeverity.Warm));
            }
            else
            {
                tips.Add(new CoolingTip(
                    "Auto-Whisper on Unplug is Armed",
                    "Unplugging will automatically switch your UX5406AA into Whisper mode (~12 W quiet envelope).",
                    CoolingAdviceSeverity.Optimal));
            }

            bool whisperOptimized = whisperProfile.WindowsPowerModeGuid.Equals(Ux5406AaHardwareSpecs.WinPowerModeEfficiency, StringComparison.OrdinalIgnoreCase)
                                    && whisperProfile.OverrideCpuBoost && whisperProfile.CpuBoost == CpuBoostMode.Disabled
                                    && whisperProfile.OverrideMaxFrequency && whisperProfile.MaxFrequencyMhz is > 0 and <= 3200;

            if (!whisperOptimized)
            {
                tips.Add(new CoolingTip(
                    "Pre-Tune Whisper Profile for Cool Unplugged Use",
                    "Use 'Apply Cool Battery Mode' to pair Whisper with Best Power Efficiency, Turbo Boost Disabled, EPP 85, and a 2.8 GHz ceiling (cuts battery heat by 10–18 °C).",
                    CoolingAdviceSeverity.Info));
            }

            tips.Add(new CoolingTip(
                "Display & Airflow Habits When Unplugged",
                "On the 14\" 3K OLED, lowering brightness below 60% and dropping to 60 Hz saves 3–6 W of total heat. Keep the Ceraluminum bottom intake vents off pillows/blankets.",
                CoolingAdviceSeverity.Info));

            return new BatteryCoolingAdvice(
                Level: CoolingAdviceSeverity.Info,
                BadgeText: "Plugged In (AC) · Unplugged Readiness",
                Summary: autoWhisperReady
                    ? "Plugged in. Your unplugged cooling checklist is ready for when you go on battery."
                    : "Plugged in. Configure Auto-Whisper now so your Zenbook stays cool automatically when unplugged.",
                IsUnplugged: false,
                CanApplyCoolPreset: !whisperOptimized || !autoWhisperReady,
                NeedsAutoSwitchSetup: !autoWhisperReady,
                Tips: tips);
        }

        // --- UNPLUGGED (ON BATTERY) LIVE ANALYSIS ---
        bool isHot = (tempC.HasValue && tempC.Value >= 72)
                     || dischargeW >= 22.0
                     || (cpuW.HasValue && cpuW.Value >= 18.0);
        bool isWarm = !isHot && (
            (tempC.HasValue && tempC.Value >= 58)
            || dischargeW >= 14.0
            || (cpuW.HasValue && cpuW.Value >= 12.0)
            || !inWhisper
            || !inEfficiencyOverlay);

        // 1. ASUS Thermal Mode check
        if (!inWhisper)
        {
            tips.Add(new CoolingTip(
                $"Switch Thermal Mode from {Ux5406AaHardwareSpecs.Modes[config.ActiveMode].Name} to Whisper",
                "Whisper lowers the UX5406AA sustained power envelope to ~12 W, preventing the dual-fan vapor chamber and Ceraluminum deck from heating up on battery.",
                isHot ? CoolingAdviceSeverity.Hot : CoolingAdviceSeverity.Warm));
        }

        // 2. Windows Power Mode overlay check
        if (!inEfficiencyOverlay)
        {
            string currentOverlay = string.IsNullOrWhiteSpace(snap.ActiveWindowsPowerMode) ? "Balanced" : snap.ActiveWindowsPowerMode;
            tips.Add(new CoolingTip(
                $"Change Windows Power Mode ({currentOverlay} → Best Power Efficiency)",
                "Best Power Efficiency parks background threads onto Panther Lake E-cores / LP-E cores instead of waking hot P-cores.",
                CoolingAdviceSeverity.Warm));
        }

        // 3. Turbo Boost & Clock Ceiling check
        if (!boostDisabled && (isHot || isWarm || (clockMhz.HasValue && clockMhz.Value >= 3200)))
        {
            string clkNote = clockMhz.HasValue ? $" (currently boosting to {clockMhz.Value / 1000.0:F2} GHz)" : "";
            tips.Add(new CoolingTip(
                $"Disable Turbo Boost or Cap CPU Clocks{clkNote}",
                "Short 4.5–4.9 GHz turbo bursts spike chassis heat on battery. Disabling CPU Turbo Boost or capping clocks to 2.8 GHz with Intel EPP 85 typically drops battery temps by 10–18 °C.",
                isHot ? CoolingAdviceSeverity.Hot : CoolingAdviceSeverity.Warm));
        }
        else if (!freqCapped && (isHot || (tempC.HasValue && tempC.Value >= 64)))
        {
            tips.Add(new CoolingTip(
                "Add a 2.8 GHz Max CPU Frequency Cap & EPP 85",
                "Even without aggressive boost, capping max frequency to 2.8 GHz and raising Intel HWP EPP to 85 smooths out thermal spikes during web browsing and video calls.",
                CoolingAdviceSeverity.Warm));
        }

        // 4. High Battery Discharge Wattage (Self-Heating Battery + OLED)
        if (dischargeW >= 16.0)
        {
            tips.Add(new CoolingTip(
                $"High Unplugged Power Draw ({dischargeW:F1} W)",
                "Drawing over 16 W warms both the SoC and the 77 Wh battery pack. Lower OLED brightness below 60%, switch display refresh from 120 Hz to 60 Hz, and close unused video/GPU browser tabs.",
                dischargeW >= 22.0 ? CoolingAdviceSeverity.Hot : CoolingAdviceSeverity.Warm));
        }

        // 5. High Chassis Temp / Airflow & Smart Governor check
        if (tempC.HasValue && tempC.Value >= 70)
        {
            tips.Add(new CoolingTip(
                $"Elevated Chassis Temp ({tempC.Value:F0} °C) — Check Bottom Airflow",
                "Keep the 11.9 mm Ceraluminum bottom intakes and rear hinge exhaust clear (avoid laps, beds, or soft fabrics). Consider enabling Smart Auto-Governor in Fan Tuning.",
                CoolingAdviceSeverity.Hot));
        }

        // 6. Auto-Switch reminder
        if (!autoWhisperReady)
        {
            tips.Add(new CoolingTip(
                "Enable Automatic Whisper Mode on Battery",
                "Turn on Auto-Switch in Automation (or click 'Apply Cool Battery Mode') so unplugging always engages your cool battery profile automatically.",
                CoolingAdviceSeverity.Info));
        }

        // 7. Optimal state confirmation when cool & well-tuned
        if (tips.Count == 0 || (!isHot && !isWarm))
        {
            string metricSummary = tempC.HasValue ? $"{tempC.Value:F0} °C" : "cool temps";
            if (dischargeW >= 0.5) metricSummary += $" · {dischargeW:F1} W draw";

            tips.Insert(0, new CoolingTip(
                $"Running Cool on Battery ({metricSummary})",
                "Whisper + Best Power Efficiency are keeping power draw and chassis heat low. For even cooler lap use, keep OLED brightness moderate (40–60%) and vents unobstructed.",
                CoolingAdviceSeverity.Optimal));
        }

        CoolingAdviceSeverity overall = isHot
            ? CoolingAdviceSeverity.Hot
            : (isWarm ? CoolingAdviceSeverity.Warm : CoolingAdviceSeverity.Optimal);

        string badge = overall switch
        {
            CoolingAdviceSeverity.Hot => $"On Battery · Hot ({(tempC.HasValue ? $"{tempC:F0} °C" : "High Load")}) — Cool Down Recommended",
            CoolingAdviceSeverity.Warm => $"On Battery · Warm ({(tempC.HasValue ? $"{tempC:F0} °C" : "Tuning Available")})",
            _ => $"On Battery · Running Cool ({(tempC.HasValue ? $"{tempC:F0} °C" : "Optimal")})"
        };

        string summary = overall switch
        {
            CoolingAdviceSeverity.Hot => "Your Zenbook S 14 is running warm on battery. Click 'Apply Cool Battery Mode' to cut power spikes and lower temps immediately.",
            CoolingAdviceSeverity.Warm => "A few quick tweaks below will lower fan noise, reduce Ceraluminum warmth, and extend your 77 Wh battery life.",
            _ => "Great thermal efficiency on battery — your current settings are keeping your UX5406AA cool and quiet."
        };

        bool alreadyCoolPreset = inWhisper && inEfficiencyOverlay && boostDisabled && freqCapped && autoWhisperReady;

        return new BatteryCoolingAdvice(
            Level: overall,
            BadgeText: badge,
            Summary: summary,
            IsUnplugged: true,
            CanApplyCoolPreset: !alreadyCoolPreset,
            NeedsAutoSwitchSetup: !autoWhisperReady,
            Tips: tips);
    }

    /// <summary>
    /// Creates an ultra-cool, whisper-quiet CPU profile tuned specifically for unplugged UX5406AA use:
    /// Best Power Efficiency overlay, Turbo Boost Disabled, Intel HWP EPP 85, and 2.80 GHz frequency cap.
    /// </summary>
    public static CpuSettings CreateCoolBatteryCpuPreset(CpuSettings? existing = null)
    {
        var preset = existing?.Clone() ?? CpuSettings.CreateDefaultFor(ThermalMode.Whisper);
        preset.WindowsPowerModeGuid = Ux5406AaHardwareSpecs.WinPowerModeEfficiency;
        preset.OverrideCpuBoost = true;
        preset.CpuBoost = CpuBoostMode.Disabled;
        preset.OverrideEpp = true;
        preset.EnergyPerformancePreference = 85;
        preset.OverrideProcessorState = true;
        preset.MinProcessorStatePercent = 5;
        preset.MaxProcessorStatePercent = 85;
        preset.OverrideMaxFrequency = true;
        preset.MaxFrequencyMhz = 2800;
        return preset;
    }
}
