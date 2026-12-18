using ZenControlS14.Core.Models;

namespace ZenControlS14.Core.Hardware;

/// <summary>
/// Software-assisted thermal mode governor with temperature hysteresis and dwell-time damping.
/// Guarantees adaptive fan &amp; power control on UX5406AA even on BIOS revisions that lock 0x00110024.
/// </summary>
public sealed class SmartFanController
{
    private ThermalMode _currentMode = ThermalMode.Standard;
    private DateTime _lastSwitchUtc = DateTime.MinValue;

    public ThermalMode CurrentMode => _currentMode;

    public void SyncExternalMode(ThermalMode mode, DateTime? nowUtc = null)
    {
        _currentMode = mode;
        _lastSwitchUtc = nowUtc ?? DateTime.UtcNow;
    }

    /// <summary>
    /// Evaluates the current CPU temperature against thresholds and returns a new ThermalMode
    /// only when hysteresis and minimum dwell time are satisfied.
    /// </summary>
    public ThermalMode? Evaluate(double cpuTempC, SmartModeFallbackConfig config, DateTime? nowUtc = null)
    {
        if (!config.Enabled) return null;

        var now = nowUtc ?? DateTime.UtcNow;
        if ((now - _lastSwitchUtc).TotalSeconds < Math.Max(1, config.MinDwellSeconds))
            return null;

        int hyst = Math.Clamp(config.HysteresisDeltaC, 2, 20);
        ThermalMode target = _currentMode;

        // Step upward immediately when crossing entry threshold
        if (cpuTempC >= config.FullSpeedEntryTempC)
            target = ThermalMode.FullSpeed;
        else if (cpuTempC >= config.PerformanceEntryTempC && _currentMode < ThermalMode.Performance)
            target = ThermalMode.Performance;
        else if (cpuTempC >= config.StandardEntryTempC && _currentMode < ThermalMode.Standard)
            target = ThermalMode.Standard;
        else
        {
            // Step downward only after cooling below (entry - hysteresis)
            switch (_currentMode)
            {
                case ThermalMode.FullSpeed when cpuTempC <= config.FullSpeedEntryTempC - hyst:
                    target = cpuTempC <= config.PerformanceEntryTempC - hyst
                        ? (cpuTempC <= config.StandardEntryTempC - hyst ? ThermalMode.Whisper : ThermalMode.Standard)
                        : ThermalMode.Performance;
                    break;

                case ThermalMode.Performance when cpuTempC <= config.PerformanceEntryTempC - hyst:
                    target = cpuTempC <= config.StandardEntryTempC - hyst
                        ? ThermalMode.Whisper
                        : ThermalMode.Standard;
                    break;

                case ThermalMode.Standard when cpuTempC <= config.StandardEntryTempC - hyst:
                    target = ThermalMode.Whisper;
                    break;
            }
        }

        if (target == _currentMode) return null;

        _currentMode = target;
        _lastSwitchUtc = now;
        return target;
    }
}
