using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using ZenControlS14.Core.Hardware;

namespace ZenControlS14.App.Native;

/// <summary>
/// Multi-source Zenbook fan RPM fallback provider:
/// 1) Dynamically locates ASUS's preinstalled signed AsusWinIO64.dll in Windows DriverStore / ASUS folders
///    (used by MyASUS System Diagnosis &amp; Zenbook/Vivobook models that omit 0x00110013 on ATKACPI).
/// 2) Falls back to WMI root\wmi AsusAtkWmi_WMNB DSTS(0x00110013 / 0x00110014).
/// </summary>
public sealed class AsusWinIoFanProvider : IDisposable
{
    private const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x00000008;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadLibraryEx(string lpFileName, IntPtr hFile, uint dwFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeLibrary(IntPtr hModule);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void VoidFn();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int IntFn();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetIndexFn(byte index);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate ulong UlongFn();

    private readonly object _sync = new();
    private IntPtr _dllHandle = IntPtr.Zero;
    private VoidFn? _shutdown;
    private IntFn? _fanCounts;
    private SetIndexFn? _setFanIndex;
    private IntFn? _fanRpm;
    private UlongFn? _cpuTemp;

    private bool _wmiChecked;
    private bool _wmiAvailable;
    private bool _disposed;

    public bool IsWinIoReady { get; private set; }
    public string? DiscoveredDllPath { get; private set; }
    public string? DiscoveredDllVersion { get; private set; }
    public int DetectedFanCount { get; private set; }
    public string StatusNote { get; private set; } = "Pending probe";
    private bool _initialized;

    public void Initialize()
    {
        if (_initialized || _disposed) return;
        _initialized = true;
        TryInitializeWinIo();
    }

    private void TryInitializeWinIo()
    {
        try
        {
            string? path = FindAsusWinIoDll();
            DiscoveredDllPath = path;
            if (path is null)
            {
                StatusNote = "AsusWinIO64.dll not found in DriverStore (install ASUS System Control Interface v3 / MyASUS)";
                return;
            }

            try
            {
                DiscoveredDllVersion = FileVersionInfo.GetVersionInfo(path).FileVersion;
            }
            catch { }

            IntPtr handle = LoadLibraryEx(path, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH);
            if (handle == IntPtr.Zero)
            {
                StatusNote = $"Found {path}, but LoadLibraryEx failed (Win32 error {Marshal.GetLastWin32Error()})";
                return;
            }

            if (!NativeLibrary.TryGetExport(handle, "InitializeWinIo", out IntPtr pInit) ||
                !NativeLibrary.TryGetExport(handle, "ShutdownWinIo", out IntPtr pShut) ||
                !NativeLibrary.TryGetExport(handle, "HealthyTable_FanCounts", out IntPtr pCounts) ||
                !NativeLibrary.TryGetExport(handle, "HealthyTable_SetFanIndex", out IntPtr pSetIdx) ||
                !NativeLibrary.TryGetExport(handle, "HealthyTable_FanRPM", out IntPtr pRpm))
            {
                FreeLibrary(handle);
                StatusNote = $"Loaded {path}, but required HealthyTable exports were missing";
                return;
            }

            var init = Marshal.GetDelegateForFunctionPointer<VoidFn>(pInit);
            _shutdown = Marshal.GetDelegateForFunctionPointer<VoidFn>(pShut);
            _fanCounts = Marshal.GetDelegateForFunctionPointer<IntFn>(pCounts);
            _setFanIndex = Marshal.GetDelegateForFunctionPointer<SetIndexFn>(pSetIdx);
            _fanRpm = Marshal.GetDelegateForFunctionPointer<IntFn>(pRpm);

            if (NativeLibrary.TryGetExport(handle, "Thermal_Read_Cpu_Temperature", out IntPtr pTemp))
                _cpuTemp = Marshal.GetDelegateForFunctionPointer<UlongFn>(pTemp);

            _dllHandle = handle;

            lock (_sync)
            {
                init();
                int count = _fanCounts();
                if (count is > 0 and <= 4)
                {
                    DetectedFanCount = count;
                    IsWinIoReady = true;
                    StatusNote = $"Active ({count} fan(s) via AsusWinIO64.dll {DiscoveredDllVersion ?? ""})".Trim();
                }
                else
                {
                    DetectedFanCount = 0;
                    IsWinIoReady = false;
                    string ver = string.IsNullOrEmpty(DiscoveredDllVersion) ? "" : $" v{DiscoveredDllVersion}";
                    StatusNote = IsRunningAsAdministrator()
                        ? $"AsusWinIO64.dll{ver} returned FanCounts={count} (ASUS SCI v3.1.41+ restricts AsusSAIO to LocalSystem)"
                        : $"AsusWinIO64.dll{ver} returned FanCounts={count} (try Restart as Administrator, or enable HWiNFO64 Shared Memory)";
                }
            }
        }
        catch (Exception ex)
        {
            IsWinIoReady = false;
            StatusNote = $"AsusWinIO64 init error: {ex.Message}";
        }
    }

    public (int? Fan1Rpm, int? Fan2Rpm) ReadWinIoFans()
    {
        if (!IsWinIoReady || _disposed || _setFanIndex is null || _fanRpm is null)
            return (null, null);

        lock (_sync)
        {
            try
            {
                int? f1 = ReadSingleWinIoFan(0);
                int? f2 = DetectedFanCount >= 2 ? ReadSingleWinIoFan(1) : null;
                return (f1, f2);
            }
            catch
            {
                return (null, null);
            }
        }
    }

    private int? ReadSingleWinIoFan(byte index)
    {
        _setFanIndex!(index);
        int rpm = _fanRpm!();
        if (rpm < 0 || rpm > 15000) return null;
        return rpm;
    }

    public double? ReadWinIoCpuTemp()
    {
        if (!IsWinIoReady || _disposed || _cpuTemp is null) return null;
        lock (_sync)
        {
            try
            {
                ulong t = _cpuTemp();
                if (t is > 10 and < 125) return t;
            }
            catch { }
            return null;
        }
    }

    /// <summary>
    /// Fallback WMI DSTS query against root\wmi AsusAtkWmi_WMNB for 0x00110013 / 0x00110014 / 0x00110031.
    /// </summary>
    public (int? Fan1Rpm, int? Fan2Rpm) ReadWmiFans()
    {
        if (_wmiChecked && !_wmiAvailable) return (null, null);

        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM AsusAtkWmi_WMNB");
            using var results = searcher.Get();
            var wmiObj = results.Cast<ManagementObject>().FirstOrDefault();
            if (wmiObj is null)
            {
                _wmiChecked = true;
                _wmiAvailable = false;
                return (null, null);
            }

            using (wmiObj)
            {
                _wmiChecked = true;
                _wmiAvailable = true;

                int? f1 = InvokeWmiDstsFan(wmiObj, AsusAcpiConstants.CpuFanRpm);
                int? f2 = InvokeWmiDstsFan(wmiObj, AsusAcpiConstants.AuxFanRpm)
                          ?? InvokeWmiDstsFan(wmiObj, AsusAcpiConstants.MidFanRpm);
                return (f1, f2);
            }
        }
        catch
        {
            _wmiChecked = true;
            _wmiAvailable = false;
            return (null, null);
        }
    }

    private static int? InvokeWmiDstsFan(ManagementObject wmiObj, uint deviceId)
    {
        try
        {
            using var inParams = wmiObj.GetMethodParameters("DSTS");
            inParams["Device_ID"] = deviceId;
            using var outParams = wmiObj.InvokeMethod("DSTS", inParams, null);
            if (outParams?["device_status"] is null) return null;
            uint raw32 = Convert.ToUInt32(outParams["device_status"]);
            return AsusAcpiProtocol.DecodeFanRpmUInt32(raw32);
        }
        catch
        {
            return null;
        }
    }

    private static string? FindAsusWinIoDll()
    {
        var candidates = new List<string>();

        void TryAdd(string p)
        {
            if (File.Exists(p)) candidates.Add(p);
        }

        // 1. Next to executable & System32
        TryAdd(Path.Combine(AppContext.BaseDirectory, "AsusWinIO64.dll"));
        TryAdd(Path.Combine(Environment.SystemDirectory, "AsusWinIO64.dll"));

        // 2. Windows DriverStore (ASUS System Control Interface v3 / ASUSSystemAnalysis)
        string driverStore = Path.Combine(Environment.SystemDirectory, "DriverStore", "FileRepository");
        if (Directory.Exists(driverStore))
        {
            try
            {
                var asusDirs = Directory.EnumerateDirectories(driverStore, "asus*", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(Directory.GetLastWriteTimeUtc);

                foreach (string dir in asusDirs)
                {
                    TryAdd(Path.Combine(dir, "ASUSSystemAnalysis", "AsusWinIO64.dll"));
                    TryAdd(Path.Combine(dir, "AsusWinIO64.dll"));
                }
            }
            catch { }
        }

        // 3. Common ASUS Program Files locations
        foreach (string pf in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                 })
        {
            if (string.IsNullOrEmpty(pf)) continue;
            string asusRoot = Path.Combine(pf, "ASUS");
            if (!Directory.Exists(asusRoot)) continue;
            try
            {
                foreach (string found in Directory.EnumerateFiles(asusRoot, "AsusWinIO64.dll", SearchOption.AllDirectories))
                    candidates.Add(found);
            }
            catch { }
        }

        return candidates.FirstOrDefault();
    }

    public static bool IsRunningAsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static bool RestartAsAdministrator(string executablePath)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = "--restarting",
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_sync)
        {
            try
            {
                if (_dllHandle != IntPtr.Zero)
                {
                    _shutdown?.Invoke();
                    FreeLibrary(_dllHandle);
                    _dllHandle = IntPtr.Zero;
                }
            }
            catch { }
        }
    }
}
