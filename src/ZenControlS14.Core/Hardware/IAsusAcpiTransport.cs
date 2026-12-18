namespace ZenControlS14.Core.Hardware;

/// <summary>
/// Low-level transport to the ASUS ATKACPI kernel driver (\\.\ATKACPI, IOCTL 0x0022240C).
/// Abstracted for unit testing and non-ASUS fallback simulation.
/// </summary>
public interface IAsusAcpiTransport : IDisposable
{
    bool IsConnected { get; }
    bool IsSimulated { get; }

    /// <summary>
    /// Executes an IOCTL request against \\.\ATKACPI.
    /// </summary>
    bool Control(uint ioControlCode, byte[] inBuffer, byte[] outBuffer);
}
