using Xunit;
using ZenControlS14.Core.Hardware;
using ZenControlS14.Core.Models;

namespace ZenControlS14.Core.Tests;

public sealed class AsusAcpiProtocolTests
{
    private sealed class RecordingTransport : IAsusAcpiTransport
    {
        public bool IsConnected => true;
        public bool IsSimulated => false;
        public List<(uint Method, uint DeviceId, byte[] Args)> Calls { get; } = new();
        public Func<uint, uint, byte[], byte[]?>? Handler { get; set; }

        public bool Control(uint ioControlCode, byte[] inBuffer, byte[] outBuffer)
        {
            Assert.Equal(AsusAcpiConstants.IoctlCode, ioControlCode);
            uint method = BitConverter.ToUInt32(inBuffer, 0);
            uint argLen = BitConverter.ToUInt32(inBuffer, 4);
            Assert.Equal((int)(8 + argLen), inBuffer.Length);

            uint deviceId = BitConverter.ToUInt32(inBuffer, 8);
            byte[] args = inBuffer[8..];
            Calls.Add((method, deviceId, args));

            byte[]? resp = Handler?.Invoke(method, deviceId, args);
            if (resp is not null)
                Array.Copy(resp, 0, outBuffer, 0, Math.Min(resp.Length, outBuffer.Length));
            return true;
        }

        public void Dispose() { }
    }

    private static byte[] ScalarResponse(int val)
    {
        byte[] b = new byte[16];
        BitConverter.GetBytes(val + 65536).CopyTo(b, 0);
        return b;
    }

    private static byte[] OkResponse()
    {
        byte[] b = new byte[16];
        BitConverter.GetBytes(1).CopyTo(b, 0);
        return b;
    }

    [Theory]
    [InlineData(ThermalMode.Standard, 0)]
    [InlineData(ThermalMode.Whisper, 1)]
    [InlineData(ThermalMode.Performance, 2)]
    [InlineData(ThermalMode.FullSpeed, 3)]
    public void ZenbookModeMapping_MatchesVivoBook0x00110019(ThermalMode mode, int expectedFirmwareId)
    {
        using var transport = new RecordingTransport
        {
            Handler = (method, id, _) =>
            {
                if (method == AsusAcpiConstants.MethodDsts && id == AsusAcpiConstants.VivoBookThermalMode)
                    return ScalarResponse(0);
                if (method == AsusAcpiConstants.MethodDevs && id == AsusAcpiConstants.VivoBookThermalMode)
                    return OkResponse();
                return null;
            }
        };
        using var acpi = new AsusAcpiProtocol(transport);

        var (ok, _) = acpi.SetThermalMode(mode);

        Assert.True(ok);
        var devs = transport.Calls.Last(c => c.Method == AsusAcpiConstants.MethodDevs);
        Assert.Equal(AsusAcpiConstants.VivoBookThermalMode, devs.DeviceId);
        Assert.Equal(expectedFirmwareId, BitConverter.ToInt32(devs.Args, 4));
    }

    [Theory]
    [InlineData(ThermalMode.Standard, 0)]
    [InlineData(ThermalMode.Performance, 1)]
    [InlineData(ThermalMode.Whisper, 2)]
    public void RogFallbackModeMapping_SwapsPerformanceAndWhisper(ThermalMode mode, int expectedRogId)
    {
        using var transport = new RecordingTransport
        {
            Handler = (method, id, _) =>
            {
                if (method == AsusAcpiConstants.MethodDsts && id == AsusAcpiConstants.RogThermalMode)
                    return ScalarResponse(0);
                if (method == AsusAcpiConstants.MethodDevs && id == AsusAcpiConstants.RogThermalMode)
                    return OkResponse();
                return null;
            }
        };
        using var acpi = new AsusAcpiProtocol(transport);

        var (ok, _) = acpi.SetThermalMode(mode);

        Assert.True(ok);
        var devs = transport.Calls.Last(c => c.Method == AsusAcpiConstants.MethodDevs);
        Assert.Equal(AsusAcpiConstants.RogThermalMode, devs.DeviceId);
        Assert.Equal(expectedRogId, BitConverter.ToInt32(devs.Args, 4));
    }

    [Fact]
    public void FanRpm_DecodesTicksDirectRpmZeroAndRejectsInvalid()
    {
        using var transport = new RecordingTransport
        {
            Handler = (method, id, _) =>
            {
                if (method == AsusAcpiConstants.MethodDsts && id == AsusAcpiConstants.CpuFanRpm)
                    return ScalarResponse(32); // 3200 RPM (100-RPM ticks)
                if (method == AsusAcpiConstants.MethodDsts && id == AsusAcpiConstants.AuxFanRpm)
                    return ScalarResponse(2850); // Direct RPM reported by newer EC
                return null;
            }
        };
        using var acpi = new AsusAcpiProtocol(transport);

        Assert.Equal(3200, acpi.GetFanRpm(FanChannel.PrimaryCpu));
        Assert.Equal(2850, acpi.GetFanRpm(FanChannel.SecondaryAux));
        Assert.Equal(0, AsusAcpiProtocol.DecodeFanRpmRaw(0));
        Assert.Null(AsusAcpiProtocol.DecodeFanRpmRaw(-1));
        Assert.Null(AsusAcpiProtocol.DecodeFanRpmRaw(20000));

        // 32-bit unsigned presence-bit decoding (including bit 19 full-speed flag & bit 31)
        Assert.Equal(6300, AsusAcpiProtocol.DecodeFanRpmUInt32(0x0009003Fu));
        Assert.Equal(3400, AsusAcpiProtocol.DecodeFanRpmUInt32(0x80010022u));
        Assert.Equal(2700, AsusAcpiProtocol.DecodeFanRpmUInt32(0x00010A8Cu));
        Assert.Equal(0, AsusAcpiProtocol.DecodeFanRpmUInt32(0x00010000u));
        Assert.Null(AsusAcpiProtocol.DecodeFanRpmUInt32(0x00000000u));
        Assert.Null(AsusAcpiProtocol.DecodeFanRpmUInt32(0xFFFFFFFEu));
        Assert.Null(AsusAcpiProtocol.DecodeFanRpmUInt32(0xFFFFFFFFu));
    }

    [Fact]
    public void FanCurve_FallsBackToRangeEndpoint_WhenBiosRejects16ByteCurve()
    {
        using var transport = new RecordingTransport
        {
            Handler = (method, id, _) =>
            {
                if (method == AsusAcpiConstants.MethodDevs && id == AsusAcpiConstants.DevsCpuFanCurve)
                    return new byte[16]; // result = 0 (rejected)
                if (method == AsusAcpiConstants.MethodDevs && id == AsusAcpiConstants.DevsCpuFanRange)
                    return OkResponse();
                return null;
            }
        };
        using var acpi = new AsusAcpiProtocol(transport);

        var curve = FanCurve.CreateCoolDefault(); // 15%..100%
        var (ok, usedFallback, _) = acpi.SetFanCurve(FanChannel.PrimaryCpu, curve);

        Assert.True(ok);
        Assert.True(usedFallback);
        var rangeCall = transport.Calls.Last(c => c.DeviceId == AsusAcpiConstants.DevsCpuFanRange);
        Assert.Equal(6, rangeCall.Args.Length); // 4-byte ID + 2-byte [min, max]
        Assert.Equal((byte)(15 * 255 / 100), rangeCall.Args[4]);
        Assert.Equal((byte)255, rangeCall.Args[5]);
    }

    [Fact]
    public void FanHysteresis_PacksDualFanSlotsAndReadsBack()
    {
        using var transport = new RecordingTransport
        {
            Handler = (method, id, _) =>
            {
                if (method == AsusAcpiConstants.MethodDsts && id == AsusAcpiConstants.FanHysteresis)
                    return ScalarResponse((6 << 8) | 3);
                if (method == AsusAcpiConstants.MethodDevs && id == AsusAcpiConstants.FanHysteresis)
                    return OkResponse();
                return null;
            }
        };
        using var acpi = new AsusAcpiProtocol(transport);

        var read = acpi.GetFanHysteresis();
        Assert.Equal((3, 6), read);

        Assert.True(acpi.SetFanHysteresis(4, 7));
        var write = transport.Calls.Last(c => c.Method == AsusAcpiConstants.MethodDevs);
        Assert.Equal(20, write.Args.Length); // 4-byte ID + 16-byte payload
        Assert.Equal(4, write.Args[4]);  // Fan 1 up
        Assert.Equal(7, write.Args[5]);  // Fan 1 down
        Assert.Equal(4, write.Args[8]);  // Fan 2 up
        Assert.Equal(7, write.Args[9]);  // Fan 2 down
    }

    [Fact]
    public void PowerLimitsAndBatteryLimit_ClampToSafeUx5406AaBounds()
    {
        using var transport = new RecordingTransport
        {
            Handler = (method, _, _) => method == AsusAcpiConstants.MethodDevs ? OkResponse() : null
        };
        using var acpi = new AsusAcpiProtocol(transport);

        Assert.True(acpi.SetBatteryChargeLimit(20)); // clamps to 40
        var batCall = transport.Calls.Last(c => c.DeviceId == AsusAcpiConstants.BatteryChargeLimit);
        Assert.Equal(40, BitConverter.ToInt32(batCall.Args, 4));

        var (pl1Ok, pl2Ok) = acpi.SetCpuPowerLimits(99, 150); // clamps to 35W / 65W
        Assert.True(pl1Ok && pl2Ok);
        var pl1Call = transport.Calls.Last(c => c.DeviceId == AsusAcpiConstants.PptSplPl1);
        var pl2Call = transport.Calls.Last(c => c.DeviceId == AsusAcpiConstants.PptSpptPl2);
        Assert.Equal(Ux5406AaHardwareSpecs.SafeMaxPl1Watts, BitConverter.ToInt32(pl1Call.Args, 4));
        Assert.Equal(Ux5406AaHardwareSpecs.SafeMaxPl2Watts, BitConverter.ToInt32(pl2Call.Args, 4));
    }

    [Fact]
    public void SimulatedTransport_ProbesAndScansCleanly()
    {
        using var acpi = new AsusAcpiProtocol(new SimulatedAcpiTransport());
        var caps = acpi.ProbeCapabilities("Zenbook S14 UX5406AA", "Intel Core Ultra 9 386H", "UX5406AA.304");

        Assert.True(caps.AcpiConnected);
        Assert.True(caps.IsSimulated);
        Assert.True(caps.SupportsVivoThermalMode);
        Assert.True(caps.SupportsPrimaryFanRpm);
        Assert.True(caps.SupportsSecondaryFanRpm);
        Assert.True(caps.SupportsFanHysteresis);
        Assert.True(caps.SupportsBatteryLimit);

        var scan = acpi.ScanEndpoints(fullRange: false);
        Assert.Contains(scan, e => e.DeviceId == AsusAcpiConstants.VivoBookThermalMode);
        Assert.Contains(scan, e => e.DeviceId == AsusAcpiConstants.FanHysteresis);
    }
}
