using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ZenControlS14.App.Native;

/// <summary>
/// Zero-driver, zero-admin ASUS EC Mailbox over HID reader (VID 0x0B05, PID 0x4543, Feature Report 0x07).
/// Used on modern 2025/2026 ASUS laptops that expose HID\ASTH0001 (usage page 0xFF32, usage 0x84)
/// to read exact 1-RPM dual-fan speeds and EC CPU temperature directly from user mode.
/// </summary>
public sealed class AsusEcHidFanProvider : IDisposable
{
    private const ushort AsusVendorId = 0x0B05;
    private const ushort AsusEcMailboxProductId = 0x4543;
    private const byte FeatureReportId = 0x07;
    private const byte StatusOk = 0x80;

    private const uint DIGCF_PRESENT = 0x00000002;
    private const uint DIGCF_DEVICEINTERFACE = 0x00000010;
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint OPEN_EXISTING = 3;

    [DllImport("hid.dll", SetLastError = true)]
    private static extern void HidD_GetHidGuid(out Guid hidGuid);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetAttributes(SafeFileHandle hidDeviceObject, ref HIDD_ATTRIBUTES attributes);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle hidDeviceObject, out IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_SetFeature(SafeFileHandle hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetFeature(SafeFileHandle hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr SetupDiGetClassDevs(
        ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(
        IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid,
        uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(
        IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData,
        IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize,
        out uint requiredSize, IntPtr deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode,
        IntPtr lpSecurityAttributes, uint dwCreationDisposition,
        uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public uint cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDD_ATTRIBUTES
    {
        public int Size;
        public ushort VendorID;
        public ushort ProductID;
        public ushort VersionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDP_CAPS
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    private readonly object _sync = new();
    private SafeFileHandle? _handle;
    private int _featureReportLen;
    private bool _disposed;

    public bool IsReady { get; private set; }
    public int DetectedFanCount { get; private set; }
    public string StatusNote { get; private set; } = "Pending probe";
    public IReadOnlyList<string> DiscoveredAsusHidDevices { get; private set; } = [];
    private bool _initialized;

    public void Initialize()
    {
        if (_initialized || _disposed) return;
        _initialized = true;
        TryInitialize();
    }

    private void TryInitialize()
    {
        var asusDevices = new List<string>();
        try
        {
            HidD_GetHidGuid(out Guid hidGuid);
            IntPtr devInfo = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (devInfo == IntPtr.Zero || devInfo.ToInt64() == -1)
            {
                StatusNote = "HID enumeration unavailable";
                return;
            }

            try
            {
                uint index = 0;
                while (true)
                {
                    var iface = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                    if (!SetupDiEnumDeviceInterfaces(devInfo, IntPtr.Zero, ref hidGuid, index++, ref iface))
                        break;

                    SetupDiGetDeviceInterfaceDetail(devInfo, ref iface, IntPtr.Zero, 0, out uint reqSize, IntPtr.Zero);
                    if (reqSize < 8 || reqSize > 4096) continue;

                    IntPtr detailBuf = Marshal.AllocHGlobal((int)reqSize);
                    try
                    {
                        Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(devInfo, ref iface, detailBuf, reqSize, out _, IntPtr.Zero))
                            continue;

                        string path = Marshal.PtrToStringUni(detailBuf + 4) ?? string.Empty;
                        if (string.IsNullOrEmpty(path)) continue;

                        if (!path.Contains("vid_0b05", StringComparison.OrdinalIgnoreCase))
                            continue;

                        var fh = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                        if (fh.IsInvalid)
                        {
                            fh.Dispose();
                            fh = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                            if (fh.IsInvalid)
                            {
                                fh.Dispose();
                                continue;
                            }
                        }

                        var attr = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                        if (!HidD_GetAttributes(fh, ref attr) || attr.VendorID != AsusVendorId)
                        {
                            fh.Dispose();
                            continue;
                        }

                        ushort usagePage = 0, usage = 0, featLen = 0;
                        if (HidD_GetPreparsedData(fh, out IntPtr ppd))
                        {
                            try
                            {
                                if (HidP_GetCaps(ppd, out var caps) >= 0)
                                {
                                    usagePage = caps.UsagePage;
                                    usage = caps.Usage;
                                    featLen = caps.FeatureReportByteLength;
                                }
                            }
                            finally
                            {
                                HidD_FreePreparsedData(ppd);
                            }
                        }

                        asusDevices.Add($"VID=0x{attr.VendorID:X4} PID=0x{attr.ProductID:X4} Page=0x{usagePage:X4} Usage=0x{usage:X2} FeatLen={featLen}");

                        if (!IsReady && attr.ProductID == AsusEcMailboxProductId && featLen >= 8)
                        {
                            _handle = fh;
                            _featureReportLen = featLen;
                            if (ProbeMailbox())
                            {
                                IsReady = true;
                                StatusNote = $"Active ({DetectedFanCount} fan(s) via ASUS EC HID 0B05:4543)";
                                continue; // keep fh open
                            }
                            _handle = null;
                        }

                        fh.Dispose();
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detailBuf);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(devInfo);
            }

            DiscoveredAsusHidDevices = asusDevices;
            if (!IsReady)
            {
                StatusNote = asusDevices.Count > 0
                    ? $"No EC HID mailbox (0B05:4543) found among {asusDevices.Count} ASUS HID interface(s)"
                    : "No ASUS EC HID mailbox (0B05:4543) exposed on this laptop";
            }
        }
        catch (Exception ex)
        {
            StatusNote = $"EC HID probe error: {ex.Message}";
            DiscoveredAsusHidDevices = asusDevices;
        }
    }

    private bool ProbeMailbox()
    {
        lock (_sync)
        {
            // FanInit: BB 01 50 -> 1 byte, then GetFanCount: DD 03 02 30 -> 1 byte
            CallMethod([0xBB, 1, 0x50], 1);
            int? count = CallMethod([0xDD, 3, 0x02, 0x30], 1);
            if (count is > 0 and <= 4)
            {
                DetectedFanCount = count.Value;
                return true;
            }
            return false;
        }
    }

    private byte? CallMethod(byte[] args, byte outputLen = 0)
    {
        if (_handle is null || _handle.IsInvalid || _featureReportLen < 8) return null;

        byte[] req = new byte[_featureReportLen];
        req[0] = FeatureReportId;
        req[1] = args[0];
        req[2] = outputLen;
        int copyLen = Math.Min(args[1], Math.Min(args.Length - 2, _featureReportLen - 3));
        if (copyLen > 0)
            Array.Copy(args, 2, req, 3, copyLen);

        if (!HidD_SetFeature(_handle, req, req.Length))
            return null;

        if (outputLen == 0) return 0;

        byte[] reply = new byte[_featureReportLen];
        reply[0] = FeatureReportId;
        reply[1] = args[0];
        reply[2] = outputLen;
        if (!HidD_GetFeature(_handle, reply, reply.Length))
            return null;

        if (reply[3] != StatusOk)
            return null;

        return reply[4];
    }

    public (int? Fan1Rpm, int? Fan2Rpm) ReadFans()
    {
        if (!IsReady || _disposed) return (null, null);

        lock (_sync)
        {
            try
            {
                int? f1 = ReadSingleFan(0);
                int? f2 = DetectedFanCount >= 2 ? ReadSingleFan(1) : null;
                return (f1, f2);
            }
            catch
            {
                return (null, null);
            }
        }
    }

    private int? ReadSingleFan(byte fanIndex)
    {
        if (CallMethod([0xDD, 3, 0x82, 0x32, fanIndex], 0) is null)
            return null;

        byte? hi = CallMethod([0xDD, 3, 0x02, 0x34], 1);
        byte? lo = CallMethod([0xDD, 3, 0x02, 0x33], 1);
        if (!hi.HasValue || !lo.HasValue) return null;

        int rpm = (hi.Value << 8) | lo.Value;
        return rpm is >= 0 and <= 15000 ? rpm : null;
    }

    public double? ReadCpuTemp()
    {
        if (!IsReady || _disposed) return null;
        lock (_sync)
        {
            try
            {
                byte? t = CallMethod([0xDD, 3, 0x02], 1);
                if (t is > 10 and < 125) return t.Value;
            }
            catch { }
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_sync)
        {
            _handle?.Dispose();
            _handle = null;
        }
    }
}
