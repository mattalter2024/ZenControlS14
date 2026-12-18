using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using ZenControlS14.Core.Models;
using ZenControlS14.Core.Services;

namespace ZenControlS14.App.Native;

/// <summary>
/// Controls Windows 11 Power Mode overlays, Processor Power Management settings
/// (Turbo Boost, Intel HWP EPP, Min/Max Processor State, Max Frequency MHz), and startup registration.
/// </summary>
public sealed class WindowsPowerService : IWindowsPowerController
{
    private static readonly Guid GuidSubProcessor = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid GuidBoostMode = new("be337238-0d82-4146-a960-4f3749d470c7");
    private static readonly Guid GuidEpp = new("36687f9e-e3a5-4dbf-b1dc-15eb381c50a3");
    private static readonly Guid GuidMinProcState = new("893dee8e-2bef-41e0-89c6-b55d0929964c");
    private static readonly Guid GuidMaxProcState = new("bc5038f7-23e0-4960-96da-33abaf5935ec");
    private static readonly Guid GuidMaxProcFreq = new("75b0ae3f-bce0-45a7-8c89-c9611c25e100");
    private static readonly Guid GuidPlanBalanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    private static readonly Guid GuidPlanHighPerf = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    private static readonly Guid GuidPlanPowerSaver = new("a1841308-3541-4fab-bc81-f71556f20b4a");
    private static readonly Guid GuidPlanUltimate = new("e9a42b02-d5df-448d-aa00-03f14749eb61");

    private const uint AccessScheme = 16;
    private const uint ErrorMoreData = 234;
    private const uint ErrorNoMoreItems = 259;

    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "ZenControlS14";

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    private static extern uint PowerGetActiveScheme(IntPtr userPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    private static extern uint PowerSetActiveScheme(IntPtr rootPowerKey, [MarshalAs(UnmanagedType.LPStruct)] Guid schemeGuid);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    private static extern uint PowerEnumerate(
        IntPtr rootPowerKey,
        IntPtr schemeGuid,
        IntPtr subGroupOfPowerSettingsGuid,
        uint accessFlags,
        uint index,
        IntPtr buffer,
        ref uint bufferSize);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    private static extern uint PowerReadFriendlyName(
        IntPtr rootPowerKey,
        [MarshalAs(UnmanagedType.LPStruct)] Guid schemeGuid,
        IntPtr subGroupOfPowerSettingsGuid,
        IntPtr powerSettingGuid,
        IntPtr buffer,
        ref uint bufferSize);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    private static extern uint PowerReadACValueIndex(
        IntPtr rootPowerKey,
        [MarshalAs(UnmanagedType.LPStruct)] Guid schemeGuid,
        [MarshalAs(UnmanagedType.LPStruct)] Guid subGroupGuid,
        [MarshalAs(UnmanagedType.LPStruct)] Guid settingGuid,
        out uint acValueIndex);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    private static extern uint PowerWriteACValueIndex(
        IntPtr rootPowerKey,
        [MarshalAs(UnmanagedType.LPStruct)] Guid schemeGuid,
        [MarshalAs(UnmanagedType.LPStruct)] Guid subGroupGuid,
        [MarshalAs(UnmanagedType.LPStruct)] Guid settingGuid,
        uint acValueIndex);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    private static extern uint PowerWriteDCValueIndex(
        IntPtr rootPowerKey,
        [MarshalAs(UnmanagedType.LPStruct)] Guid schemeGuid,
        [MarshalAs(UnmanagedType.LPStruct)] Guid subGroupGuid,
        [MarshalAs(UnmanagedType.LPStruct)] Guid settingGuid,
        uint dcValueIndex);

    [DllImport("powrprof.dll", EntryPoint = "PowerGetEffectiveOverlayScheme")]
    private static extern uint PowerGetEffectiveOverlayScheme(out Guid effectiveOverlayGuid);

    [DllImport("powrprof.dll", EntryPoint = "PowerGetActualOverlayScheme")]
    private static extern uint PowerGetActualOverlayScheme(out Guid actualOverlayGuid);

    [DllImport("powrprof.dll", EntryPoint = "PowerSetActiveOverlayScheme")]
    private static extern uint PowerSetActiveOverlayScheme(ref Guid overlaySchemeGuid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private static Guid GetActiveSchemeGuid()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr ptr) == 0 && ptr != IntPtr.Zero)
        {
            try
            {
                return Marshal.PtrToStructure<Guid>(ptr);
            }
            finally
            {
                LocalFree(ptr);
            }
        }
        return GuidPlanBalanced;
    }

    private static string ReadSchemeFriendlyName(Guid schemeGuid)
    {
        try
        {
            uint size = 0;
            uint res = PowerReadFriendlyName(IntPtr.Zero, schemeGuid, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref size);
            if ((res == 0 || res == ErrorMoreData) && size is > 0 and < 4096)
            {
                IntPtr buf = Marshal.AllocHGlobal((int)size);
                try
                {
                    if (PowerReadFriendlyName(IntPtr.Zero, schemeGuid, IntPtr.Zero, IntPtr.Zero, buf, ref size) == 0)
                    {
                        string? name = Marshal.PtrToStringUni(buf)?.Trim();
                        if (!string.IsNullOrWhiteSpace(name))
                            return name;
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
        }
        catch { }

        if (schemeGuid == GuidPlanBalanced) return "Balanced";
        if (schemeGuid == GuidPlanHighPerf) return "High Performance";
        if (schemeGuid == GuidPlanPowerSaver) return "Power Saver";
        if (schemeGuid == GuidPlanUltimate) return "Ultimate Performance";
        return schemeGuid.ToString("B");
    }

    public static bool IsEnergySaverActive()
    {
        try
        {
            if (GetSystemPowerStatus(out var sps))
                return sps.SystemStatusFlag == 1;
        }
        catch { }
        return false;
    }

    public static string NormalizeOverlayGuid(Guid guid)
    {
        string s = guid.ToString().ToLowerInvariant();
        if (s == Ux5406AaHardwareSpecs.WinPowerModeEfficiency)
            return Ux5406AaHardwareSpecs.WinPowerModeEfficiency;
        if (s == Ux5406AaHardwareSpecs.WinPowerModePerformance)
            return Ux5406AaHardwareSpecs.WinPowerModePerformance;
        // Both Guid.Empty (00000000-...) and Balanced personality (381b4222-...) represent Balanced overlay
        return Ux5406AaHardwareSpecs.WinPowerModeBalanced;
    }

    public IReadOnlyList<PowerPlanInfo> GetAvailablePowerPlans()
    {
        var list = new List<PowerPlanInfo>();
        Guid active = GetActiveSchemeGuid();

        try
        {
            uint index = 0;
            uint guidSize = (uint)Marshal.SizeOf<Guid>();
            IntPtr buf = Marshal.AllocHGlobal((int)guidSize);
            try
            {
                while (index < 32)
                {
                    uint size = guidSize;
                    uint status = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, AccessScheme, index++, buf, ref size);
                    if (status == ErrorNoMoreItems) break;
                    if (status != 0) break;

                    Guid g = Marshal.PtrToStructure<Guid>(buf);
                    string name = ReadSchemeFriendlyName(g);
                    list.Add(new PowerPlanInfo(g, name, g == active));
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
        catch { }

        if (list.Count == 0)
            list.Add(new PowerPlanInfo(active, ReadSchemeFriendlyName(active), true));

        return list;
    }

    public PowerPlanInfo GetActivePowerPlan()
    {
        Guid active = GetActiveSchemeGuid();
        return new PowerPlanInfo(active, ReadSchemeFriendlyName(active), true);
    }

    public (bool Success, string Detail) SetActivePowerPlan(Guid schemeGuid)
    {
        try
        {
            uint status = PowerSetActiveScheme(IntPtr.Zero, schemeGuid);
            string name = ReadSchemeFriendlyName(schemeGuid);
            return status == 0
                ? (true, $"Windows Power Plan switched to {name}")
                : (false, $"Windows Power Plan switch returned code {status}");
        }
        catch (Exception ex)
        {
            return (false, $"Power plan switch error: {ex.Message}");
        }
    }

    public (bool Success, string Detail) SetWindowsPowerModeOverlay(string overlayGuid)
    {
        if (!Guid.TryParse(overlayGuid, out Guid target))
            return (false, "Invalid Windows Power Mode GUID");

        try
        {
            // Windows 11 Power Mode overlays require the Balanced base scheme to take effect
            if (GetActiveSchemeGuid() != GuidPlanBalanced)
                PowerSetActiveScheme(IntPtr.Zero, GuidPlanBalanced);

            uint status = PowerSetActiveOverlayScheme(ref target);
            string label = FormatPowerModeLabel(overlayGuid);

            if (status == 0)
            {
                string saverNote = IsEnergySaverActive() ? " (note: Windows Energy Saver is currently active)" : "";
                return (true, $"Windows Power Mode set to {label}{saverNote}");
            }

            return (false, $"Windows Power Mode returned code {status}");
        }
        catch (Exception ex)
        {
            return (false, $"Windows Power Mode error: {ex.Message}");
        }
    }

    private static void WriteSettingAcDc(Guid scheme, Guid settingGuid, uint value)
    {
        PowerWriteACValueIndex(IntPtr.Zero, scheme, GuidSubProcessor, settingGuid, value);
        PowerWriteDCValueIndex(IntPtr.Zero, scheme, GuidSubProcessor, settingGuid, value);
    }

    private static uint? ReadSettingAc(Guid settingGuid)
    {
        var scheme = GetActiveSchemeGuid();
        if (PowerReadACValueIndex(IntPtr.Zero, scheme, GuidSubProcessor, settingGuid, out uint val) == 0)
            return val;
        return null;
    }

    public void ApplyCpuSettings(CpuSettings settings)
    {
        // Ensure Balanced base plan is active for modern Windows 11 overlays to take effect
        var activeScheme = GetActiveSchemeGuid();
        if (activeScheme != GuidPlanBalanced)
        {
            PowerSetActiveScheme(IntPtr.Zero, GuidPlanBalanced);
            activeScheme = GuidPlanBalanced;
        }

        if (Guid.TryParse(settings.WindowsPowerModeGuid, out Guid overlayGuid))
        {
            try
            {
                PowerSetActiveOverlayScheme(ref overlayGuid);
            }
            catch
            {
                // Older Windows builds
            }
        }

        bool dirty = false;

        if (settings.OverrideCpuBoost)
        {
            WriteSettingAcDc(activeScheme, GuidBoostMode, (uint)settings.CpuBoost);
            dirty = true;
        }

        if (settings.OverrideEpp)
        {
            uint epp = (uint)Math.Clamp(settings.EnergyPerformancePreference, 0, 100);
            WriteSettingAcDc(activeScheme, GuidEpp, epp);
            dirty = true;
        }

        if (settings.OverrideProcessorState)
        {
            uint minState = (uint)Math.Clamp(settings.MinProcessorStatePercent, 0, 100);
            uint maxState = (uint)Math.Clamp(Math.Max(settings.MaxProcessorStatePercent, (int)minState), 5, 100);
            WriteSettingAcDc(activeScheme, GuidMinProcState, minState);
            WriteSettingAcDc(activeScheme, GuidMaxProcState, maxState);
            dirty = true;
        }

        if (settings.OverrideMaxFrequency)
        {
            uint freq = (uint)Math.Clamp(settings.MaxFrequencyMhz, 0, 6000);
            WriteSettingAcDc(activeScheme, GuidMaxProcFreq, freq);
            dirty = true;
        }

        if (dirty)
        {
            PowerSetActiveScheme(IntPtr.Zero, activeScheme);
        }
    }

    public string GetActivePowerModeGuid()
    {
        try
        {
            // Prefer Effective overlay (live active mode), fall back to Actual overlay
            if (PowerGetEffectiveOverlayScheme(out Guid eff) == 0)
                return NormalizeOverlayGuid(eff);
            if (PowerGetActualOverlayScheme(out Guid actual) == 0)
                return NormalizeOverlayGuid(actual);
        }
        catch { }
        return Ux5406AaHardwareSpecs.WinPowerModeBalanced;
    }

    public CpuBoostMode? GetCpuBoostMode()
    {
        var raw = ReadSettingAc(GuidBoostMode);
        if (raw is null || raw > 6) return null;
        return (CpuBoostMode)raw.Value;
    }

    public int? GetMaxProcessorStatePercent()
    {
        var raw = ReadSettingAc(GuidMaxProcState);
        return raw is <= 100 ? (int)raw.Value : null;
    }

    public int? GetEnergyPerformancePreference()
    {
        var raw = ReadSettingAc(GuidEpp);
        return raw is <= 100 ? (int)raw.Value : null;
    }

    public int? GetMaxProcessorFrequencyMhz()
    {
        var raw = ReadSettingAc(GuidMaxProcFreq);
        return raw is <= 10000 ? (int)raw.Value : null;
    }

    public void SetStartWithWindows(bool enabled, string executablePath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key is null) return;

            if (enabled)
                key.SetValue(RunValueName, $"\"{executablePath}\" --minimized");
            else if (key.GetValue(RunValueName) is not null)
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
        }
        catch
        {
            // Registry locked by group policy
        }
    }

    /// <summary>
    /// Detects running ASUS services/processes known to conflict with custom fan/mode writes.
    /// </summary>
    public static IReadOnlyList<string> DetectConflictingAsusProcesses()
    {
        string[] known =
        [
            "AsusOptimization",
            "AsusSystemDiagnosis",
            "AsusSwitch",
            "ArmouryCrate",
            "ArmouryCrate.UserSessionHelper"
        ];

        var found = new List<string>();
        foreach (string proc in known)
        {
            try
            {
                if (Process.GetProcessesByName(proc).Length > 0)
                    found.Add(proc);
            }
            catch { }
        }
        return found;
    }

    public static string FormatPowerModeLabel(string? guid) => guid?.ToLowerInvariant() switch
    {
        Ux5406AaHardwareSpecs.WinPowerModeEfficiency => "Best Power Efficiency",
        Ux5406AaHardwareSpecs.WinPowerModeBalanced => "Balanced",
        Ux5406AaHardwareSpecs.WinPowerModePerformance => "Best Performance",
        _ => "Balanced"
    };
}
