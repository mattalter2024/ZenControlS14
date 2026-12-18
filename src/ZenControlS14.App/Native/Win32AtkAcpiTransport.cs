using System.Runtime.InteropServices;
using ZenControlS14.Core.Hardware;

namespace ZenControlS14.App.Native;

/// <summary>
/// Direct Win32 kernel transport to \\.\ATKACPI (ASUS System Control Interface v3).
/// Requires no custom unsigned drivers — uses ASUS's signed preinstalled ACPI interface.
/// </summary>
public sealed class Win32AtkAcpiTransport : IAsusAcpiTransport
{
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
    private static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice,
        uint dwIoControlCode,
        byte[] lpInBuffer,
        uint nInBufferSize,
        byte[] lpOutBuffer,
        uint nOutBufferSize,
        ref uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private IntPtr _handle = INVALID_HANDLE_VALUE;
    private bool _disposed;

    public bool IsConnected => !_disposed && _handle != INVALID_HANDLE_VALUE && _handle != IntPtr.Zero;
    public bool IsSimulated => false;
    public int LastWin32Error { get; private set; }

    public Win32AtkAcpiTransport()
    {
        try
        {
            _handle = CreateFile(
                AsusAcpiConstants.DevicePath,
                GENERIC_READ | GENERIC_WRITE,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                FILE_ATTRIBUTE_NORMAL,
                IntPtr.Zero);

            if (_handle == INVALID_HANDLE_VALUE)
                LastWin32Error = Marshal.GetLastWin32Error();
        }
        catch
        {
            _handle = INVALID_HANDLE_VALUE;
        }
    }

    public bool Control(uint ioControlCode, byte[] inBuffer, byte[] outBuffer)
    {
        if (!IsConnected) return false;
        uint bytesReturned = 0;
        bool ok = DeviceIoControl(
            _handle,
            ioControlCode,
            inBuffer,
            (uint)inBuffer.Length,
            outBuffer,
            (uint)outBuffer.Length,
            ref bytesReturned,
            IntPtr.Zero);

        if (!ok)
            LastWin32Error = Marshal.GetLastWin32Error();
        return ok;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_handle != INVALID_HANDLE_VALUE && _handle != IntPtr.Zero)
        {
            CloseHandle(_handle);
            _handle = INVALID_HANDLE_VALUE;
        }
    }
}
