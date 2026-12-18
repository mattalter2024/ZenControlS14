using ZenControlS14.Core.Models;

namespace ZenControlS14.Core.Hardware;

/// <summary>
/// Realistic UX5406AA ATKACPI simulator used automatically when \\.\ATKACPI is not available
/// (e.g., testing on a non-ASUS machine or before ASUS System Control Interface v3 is installed).
/// </summary>
public sealed class SimulatedAcpiTransport : IAsusAcpiTransport
{
    private int _vivoMode = 0; // Standard
    private int _batteryLimit = 80;
    private int _pl1Watts = 28;
    private int _pl2Watts = 57;
    private byte _hystUp = 3;
    private byte _hystDown = 6;
    private byte[] _cpuCurve = FanCurve.CreateBalancedDefault().ToAcpiBytes();
    private byte[] _auxCurve = FanCurve.CreateBalancedDefault().ToAcpiBytes();
    private double _simTemp = 48.0;
    private readonly Random _rng = new();

    public bool IsConnected => true;
    public bool IsSimulated => true;

    public bool Control(uint ioControlCode, byte[] inBuffer, byte[] outBuffer)
    {
        if (ioControlCode != AsusAcpiConstants.IoctlCode || inBuffer.Length < 12)
            return false;

        Array.Clear(outBuffer, 0, outBuffer.Length);

        uint method = BitConverter.ToUInt32(inBuffer, 0);
        uint deviceId = BitConverter.ToUInt32(inBuffer, 8);

        if (method == AsusAcpiConstants.MethodDsts)
        {
            HandleDsts(deviceId, inBuffer, outBuffer);
            return true;
        }

        if (method == AsusAcpiConstants.MethodDevs)
        {
            HandleDevs(deviceId, inBuffer, outBuffer);
            return true;
        }

        return true;
    }

    private void StepThermalModel()
    {
        double targetTemp = _vivoMode switch
        {
            1 => 44.0, // Whisper
            0 => 53.0, // Standard
            2 => 68.0, // Performance
            3 => 62.0, // Full-Speed
            _ => 53.0
        };
        _simTemp += (targetTemp - _simTemp) * 0.15 + (_rng.NextDouble() - 0.5) * 1.8;
        _simTemp = Math.Clamp(_simTemp, 34.0, 92.0);
    }

    private void HandleDsts(uint deviceId, byte[] inBuffer, byte[] outBuffer)
    {
        StepThermalModel();

        switch (deviceId)
        {
            case AsusAcpiConstants.VivoBookThermalMode:
                WriteScalar(outBuffer, _vivoMode);
                break;

            case AsusAcpiConstants.CpuFanRpm:
                WriteScalar(outBuffer, ComputeSimulatedFanTicks(_cpuCurve, offset: 0));
                break;

            case AsusAcpiConstants.AuxFanRpm:
                WriteScalar(outBuffer, ComputeSimulatedFanTicks(_auxCurve, offset: -1));
                break;

            case AsusAcpiConstants.TempCpu:
                WriteScalar(outBuffer, (int)Math.Round(_simTemp));
                break;

            case AsusAcpiConstants.TempAux:
                WriteScalar(outBuffer, (int)Math.Round(_simTemp - 4.0));
                break;

            case AsusAcpiConstants.BatteryChargeLimit:
                WriteScalar(outBuffer, _batteryLimit);
                break;

            case AsusAcpiConstants.PptSplPl1:
                WriteScalar(outBuffer, _pl1Watts);
                break;

            case AsusAcpiConstants.PptSpptPl2:
                WriteScalar(outBuffer, _pl2Watts);
                break;

            case AsusAcpiConstants.FanHysteresis:
                WriteScalar(outBuffer, (_hystDown << 8) | _hystUp);
                break;

            case AsusAcpiConstants.IntelCoresMax:
                WriteScalar(outBuffer, (12 << 8) | 4); // 4P + 12E/LPE (Core Ultra 9 386H)
                break;

            case AsusAcpiConstants.DevsCpuFanCurve:
                Array.Copy(_cpuCurve, 0, outBuffer, 0, Math.Min(_cpuCurve.Length, outBuffer.Length));
                break;

            case AsusAcpiConstants.DevsAuxFanCurve:
                Array.Copy(_auxCurve, 0, outBuffer, 0, Math.Min(_auxCurve.Length, outBuffer.Length));
                break;

            case AsusAcpiConstants.DevsCpuFanFloor:
                var floor = FanCurve.CreateWhisperDefault().ToAcpiBytes();
                Array.Copy(floor, 0, outBuffer, 0, Math.Min(floor.Length, outBuffer.Length));
                break;
        }
    }

    private int ComputeSimulatedFanTicks(byte[] curveBytes, int offset)
    {
        if (_vivoMode == 3) return Math.Max(0, 52 + offset); // ~5200 RPM Full-Speed
        var curve = FanCurve.FromAcpiBytes(curveBytes) ?? FanCurve.CreateBalancedDefault();
        double duty = curve.EvaluateDuty(_simTemp);
        if (_vivoMode == 1) duty *= 0.72;
        if (_vivoMode == 2) duty = Math.Min(100, duty * 1.18);
        int ticks = (int)Math.Round(duty * 0.52) + offset; // 0..5200 RPM
        return Math.Clamp(ticks, 0, 58);
    }

    private void HandleDevs(uint deviceId, byte[] inBuffer, byte[] outBuffer)
    {
        if (inBuffer.Length < 16) return;

        switch (deviceId)
        {
            case AsusAcpiConstants.VivoBookThermalMode:
                int mode = BitConverter.ToInt32(inBuffer, 12);
                if (mode is >= 0 and <= 3)
                {
                    _vivoMode = mode;
                    WriteOk(outBuffer);
                }
                break;

            case AsusAcpiConstants.DevsCpuFanCurve when inBuffer.Length >= 28:
                Array.Copy(inBuffer, 12, _cpuCurve, 0, 16);
                WriteOk(outBuffer);
                break;

            case AsusAcpiConstants.DevsAuxFanCurve when inBuffer.Length >= 28:
                Array.Copy(inBuffer, 12, _auxCurve, 0, 16);
                WriteOk(outBuffer);
                break;

            case AsusAcpiConstants.FanHysteresis when inBuffer.Length >= 14:
                _hystUp = inBuffer[12];
                _hystDown = inBuffer[13];
                WriteOk(outBuffer);
                break;

            case AsusAcpiConstants.BatteryChargeLimit:
                _batteryLimit = Math.Clamp(BitConverter.ToInt32(inBuffer, 12), 40, 100);
                WriteOk(outBuffer);
                break;

            case AsusAcpiConstants.PptSplPl1:
                _pl1Watts = BitConverter.ToInt32(inBuffer, 12);
                WriteOk(outBuffer);
                break;

            case AsusAcpiConstants.PptSpptPl2:
                _pl2Watts = BitConverter.ToInt32(inBuffer, 12);
                WriteOk(outBuffer);
                break;
        }
    }

    private static void WriteScalar(byte[] outBuffer, int value)
    {
        BitConverter.GetBytes(value + 65536).CopyTo(outBuffer, 0);
    }

    private static void WriteOk(byte[] outBuffer)
    {
        BitConverter.GetBytes(1).CopyTo(outBuffer, 0);
    }

    public void Dispose()
    {
    }
}
