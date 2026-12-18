using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace ZenControlS14.App.Native;

/// <summary>
/// Read-only fallback fan RPM sensor bridge supporting:
/// 1) HWiNFO64 Shared Memory (Global\HWiNFO_SENS_SM2) when HWiNFO64 is running with Shared Memory enabled.
/// 2) LibreHardwareMonitor / OpenHardwareMonitor WMI Sensor namespaces.
/// 3) Standard Windows WMI Win32_Fan (ACPI _FST fan devices).
/// Zero kernel drivers installed; fails gracefully with zero overhead when not present.
/// </summary>
public sealed class ExternalSensorFanProvider
{
    private const uint FILE_MAP_READ = 0x0004;
    private const string HwInfoSharedMemName = @"Global\HWiNFO_SENS_SM2";
    private const uint HwInfoReadingTypeFan = 4;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenFileMapping(uint dwDesiredAccess, bool bInheritHandle, string lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr MapViewOfFile(IntPtr hFileMappingObject, uint dwDesiredAccess, uint dwFileOffsetHigh, uint dwFileOffsetLow, UIntPtr dwNumberOfBytesToMap);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UnmapViewOfFile(IntPtr lpBaseAddress);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct HwInfoHeader
    {
        public uint Signature;            // "HWiS" = 0x53695748
        public uint Version;
        public uint Revision;
        public long PollTime;
        public uint OffsetOfSensorSection;
        public uint SizeOfSensorElement;
        public uint NumSensorElements;
        public uint OffsetOfReadingSection;
        public uint SizeOfReadingElement;
        public uint NumReadingElements;
    }

    private DateTime _lastSlowProbeUtc = DateTime.MinValue;
    private bool _lhmAvailable = true;
    private bool _win32FanAvailable = true;

    public string StatusNote { get; private set; } = "Standby (HWiNFO SM2 / LHM WMI / Win32_Fan)";

    public (int? Fan1Rpm, int? Fan2Rpm, string? Source) ReadFans()
    {
        // 1. HWiNFO64 Shared Memory (fast, non-blocking, zero WMI overhead)
        var (h1, h2) = TryReadHwInfoSharedMemory();
        if (h1.HasValue || h2.HasValue)
        {
            StatusNote = "Active via HWiNFO64 Shared Memory";
            return (h1, h2, "HWiNFO64 Shared Memory");
        }

        // Throttle WMI fallback probes slightly so we never spam WMI when unavailable
        bool allowSlowProbe = (DateTime.UtcNow - _lastSlowProbeUtc).TotalSeconds >= 4.0;

        // 2. LibreHardwareMonitor / OpenHardwareMonitor WMI
        if (_lhmAvailable && allowSlowProbe)
        {
            var (l1, l2, ns) = TryReadHardwareMonitorWmi();
            if (l1.HasValue || l2.HasValue)
            {
                StatusNote = $"Active via {ns} WMI";
                return (l1, l2, $"{ns} WMI");
            }
        }

        // 3. Standard Windows Win32_Fan (ACPI _FST)
        if (_win32FanAvailable && allowSlowProbe)
        {
            var (w1, w2) = TryReadWin32Fan();
            if (w1.HasValue || w2.HasValue)
            {
                StatusNote = "Active via Windows WMI (Win32_Fan)";
                return (w1, w2, "Windows Win32_Fan");
            }
        }

        if (allowSlowProbe)
        {
            _lastSlowProbeUtc = DateTime.UtcNow;
            StatusNote = "No external sensor bridge active (tip: HWiNFO64 Shared Memory supported automatically)";
        }

        return (null, null, null);
    }

    private static (int? Fan1, int? Fan2) TryReadHwInfoSharedMemory()
    {
        IntPtr mapHandle = IntPtr.Zero;
        IntPtr viewPtr = IntPtr.Zero;
        try
        {
            mapHandle = OpenFileMapping(FILE_MAP_READ, false, HwInfoSharedMemName);
            if (mapHandle == IntPtr.Zero) return (null, null);

            viewPtr = MapViewOfFile(mapHandle, FILE_MAP_READ, 0, 0, UIntPtr.Zero);
            if (viewPtr == IntPtr.Zero) return (null, null);

            var hdr = Marshal.PtrToStructure<HwInfoHeader>(viewPtr);
            if (hdr.NumReadingElements == 0 || hdr.NumReadingElements > 4096 || hdr.SizeOfReadingElement < 304)
                return (null, null);

            var fans = new List<(string Label, int Rpm)>();
            long baseOffset = hdr.OffsetOfReadingSection;

            for (uint i = 0; i < hdr.NumReadingElements; i++)
            {
                IntPtr elemPtr = new IntPtr(viewPtr.ToInt64() + baseOffset + i * hdr.SizeOfReadingElement);
                uint readingType = (uint)Marshal.ReadInt32(elemPtr, 0);
                if (readingType != HwInfoReadingTypeFan) continue;

                // Layout in HWiNFO_SENSORS_READING_ELEMENT (Pack=1):
                // 0: uint tReading (4)
                // 4: uint dwSensorIndex (4)
                // 8: uint dwReadingID (4)
                // 12: char szLabelOrig[128]
                // 140: char szLabelUser[128]
                // 268: char szUnit[16]
                // 284: double Value (8)
                double val = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(elemPtr, 284));
                if (double.IsNaN(val) || double.IsInfinity(val) || val < 0 || val > 15000)
                    continue;

                string label = ReadAnsiString(elemPtr + 140, 128);
                if (string.IsNullOrWhiteSpace(label))
                    label = ReadAnsiString(elemPtr + 12, 128);

                fans.Add((label, (int)Math.Round(val)));
            }

            if (fans.Count == 0) return (null, null);

            // Prefer CPU / Fan 1 first
            int? cpu = fans.FirstOrDefault(f => f.Label.Contains("CPU", StringComparison.OrdinalIgnoreCase)).Rpm;
            bool hasCpuMatch = fans.Any(f => f.Label.Contains("CPU", StringComparison.OrdinalIgnoreCase));
            if (hasCpuMatch)
            {
                var other = fans.FirstOrDefault(f => !f.Label.Contains("CPU", StringComparison.OrdinalIgnoreCase));
                int? fan2 = !string.IsNullOrEmpty(other.Label) ? other.Rpm : (fans.Count >= 2 ? fans[1].Rpm : null);
                return (cpu, fan2);
            }

            return (fans[0].Rpm, fans.Count >= 2 ? fans[1].Rpm : null);
        }
        catch
        {
            return (null, null);
        }
        finally
        {
            if (viewPtr != IntPtr.Zero) UnmapViewOfFile(viewPtr);
            if (mapHandle != IntPtr.Zero) CloseHandle(mapHandle);
        }
    }

    private static string ReadAnsiString(IntPtr ptr, int maxLen)
    {
        byte[] buf = new byte[maxLen];
        Marshal.Copy(ptr, buf, 0, maxLen);
        int zero = Array.IndexOf(buf, (byte)0);
        return Encoding.ASCII.GetString(buf, 0, zero >= 0 ? zero : maxLen).Trim();
    }

    private (int? Fan1, int? Fan2, string Namespace) TryReadHardwareMonitorWmi()
    {
        foreach (string ns in new[] { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" })
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(ns, "SELECT Name, Value FROM Sensor WHERE SensorType = 'Fan'");
                using var results = searcher.Get();
                var fans = new List<int>();
                foreach (ManagementObject obj in results.Cast<ManagementObject>())
                {
                    using (obj)
                    {
                        if (obj["Value"] is null) continue;
                        double v = Convert.ToDouble(obj["Value"]);
                        if (v is >= 0 and <= 15000)
                            fans.Add((int)Math.Round(v));
                    }
                }
                if (fans.Count > 0)
                    return (fans[0], fans.Count >= 2 ? fans[1] : null, ns.Split('\\').Last());
            }
            catch
            {
                // Namespace not present
            }
        }

        _lhmAvailable = false;
        return (null, null, string.Empty);
    }

    private (int? Fan1, int? Fan2) TryReadWin32Fan()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\cimv2", "SELECT DesiredSpeed FROM Win32_Fan");
            using var results = searcher.Get();
            var fans = new List<int>();
            foreach (ManagementObject obj in results.Cast<ManagementObject>())
            {
                using (obj)
                {
                    if (obj["DesiredSpeed"] is null) continue;
                    ulong speed = Convert.ToUInt64(obj["DesiredSpeed"]);
                    if (speed is > 0 and <= 15000)
                        fans.Add((int)speed);
                }
            }
            if (fans.Count > 0)
                return (fans[0], fans.Count >= 2 ? fans[1] : null);
        }
        catch
        {
            _win32FanAvailable = false;
        }
        return (null, null);
    }
}
