using System.Collections.Concurrent;
using ZenControlS14.Core.Models;

namespace ZenControlS14.Core.Hardware;

/// <summary>
/// High-level protocol implementation over ASUS ATKACPI (DSTS/DEVS/INIT/WDOG)
/// tuned for ASUS Zenbook S 14 (UX5406AA) firmware semantics.
/// </summary>
public sealed class AsusAcpiProtocol : IDisposable
{
    private readonly IAsusAcpiTransport _transport;
    private readonly ConcurrentDictionary<uint, bool> _supportCache = new();
    private readonly object _ioLock = new();

    public bool IsConnected => _transport.IsConnected;
    public bool IsSimulated => _transport.IsSimulated;

    public AsusAcpiProtocol(IAsusAcpiTransport transport)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
    }

    public byte[] CallMethod(uint methodId, byte[] args, int outBufferSize = 16)
    {
        byte[] acpiBuf = new byte[8 + args.Length];
        byte[] outBuffer = new byte[outBufferSize];

        BitConverter.GetBytes(methodId).CopyTo(acpiBuf, 0);
        BitConverter.GetBytes((uint)args.Length).CopyTo(acpiBuf, 4);
        if (args.Length > 0)
            Array.Copy(args, 0, acpiBuf, 8, args.Length);

        lock (_ioLock)
        {
            _transport.Control(AsusAcpiConstants.IoctlCode, acpiBuf, outBuffer);
        }

        return outBuffer;
    }

    public byte[] DeviceInit() => CallMethod(AsusAcpiConstants.MethodInit, new byte[8]);

    public byte[] DeviceWatchDog() => CallMethod(AsusAcpiConstants.MethodWdog, new byte[8]);

    /// <summary>
    /// Reads a scalar DSTS status value. Returns negative if the endpoint is unsupported.
    /// </summary>
    public int DeviceGet(uint deviceId)
    {
        if (!IsConnected) return -1;
        byte[] args = new byte[8];
        BitConverter.GetBytes(deviceId).CopyTo(args, 0);
        byte[] result = CallMethod(AsusAcpiConstants.MethodDsts, args, 16);
        return BitConverter.ToInt32(result, 0) - 65536;
    }

    /// <summary>
    /// Reads a multi-byte DSTS response buffer (used for fan curves, floor tables, battery rate).
    /// </summary>
    public byte[] DeviceGetBuffer(uint deviceId, uint statusArg = 0, int outSize = 16)
    {
        if (!IsConnected) return new byte[outSize];
        byte[] args = new byte[8];
        BitConverter.GetBytes(deviceId).CopyTo(args, 0);
        BitConverter.GetBytes(statusArg).CopyTo(args, 4);
        return CallMethod(AsusAcpiConstants.MethodDsts, args, outSize);
    }

    /// <summary>
    /// Reads a larger DSTS buffer (used by the diagnostic scanner to detect multi-byte responses).
    /// </summary>
    public byte[] DeviceGetLarge(uint deviceId, int extraIn = 8, int outSize = 64)
    {
        if (!IsConnected) return new byte[outSize];
        byte[] args = new byte[4 + extraIn];
        BitConverter.GetBytes(deviceId).CopyTo(args, 0);
        return CallMethod(AsusAcpiConstants.MethodDsts, args, outSize);
    }

    /// <summary>
    /// Writes a 32-bit scalar DEVS control value. Returns 1 on firmware success.
    /// </summary>
    public int DeviceSet(uint deviceId, int value)
    {
        if (!IsConnected) return -1;
        byte[] args = new byte[8];
        BitConverter.GetBytes(deviceId).CopyTo(args, 0);
        BitConverter.GetBytes((uint)value).CopyTo(args, 4);
        byte[] result = CallMethod(AsusAcpiConstants.MethodDevs, args, 16);
        return BitConverter.ToInt32(result, 0);
    }

    /// <summary>
    /// Writes a variable-length byte array DEVS payload (used for 16-byte fan curves & hysteresis).
    /// </summary>
    public int DeviceSet(uint deviceId, byte[] payload)
    {
        if (!IsConnected) return -1;
        byte[] args = new byte[4 + payload.Length];
        BitConverter.GetBytes(deviceId).CopyTo(args, 0);
        payload.CopyTo(args, 4);
        byte[] result = CallMethod(AsusAcpiConstants.MethodDevs, args, 16);
        return BitConverter.ToInt32(result, 0);
    }

    public bool IsSupported(uint deviceId)
    {
        if (!IsConnected) return false;
        return _supportCache.GetOrAdd(deviceId, id => DeviceGet(id) >= 0);
    }

    public void ClearSupportCache() => _supportCache.Clear();

    /// <summary>
    /// Maps ThermalMode to the Zenbook/VivoBook 0x00110019 firmware integer ID.
    /// IMPORTANT: On Zenbook/VivoBook (0x00110019), 0=Standard, 1=Whisper, 2=Performance, 3=Full-Speed.
    /// </summary>
    public static int ToVivoModeId(ThermalMode mode) => mode switch
    {
        ThermalMode.Standard => 0,
        ThermalMode.Whisper => 1,
        ThermalMode.Performance => 2,
        ThermalMode.FullSpeed => 3,
        _ => 0
    };

    /// <summary>
    /// Maps ThermalMode to the ROG 0x00120075 firmware integer ID (1 and 2 are swapped vs Zenbook).
    /// </summary>
    public static int ToRogModeId(ThermalMode mode) => mode switch
    {
        ThermalMode.Standard => 0,
        ThermalMode.Performance => 1,
        ThermalMode.Whisper => 2,
        ThermalMode.FullSpeed => 3,
        _ => 0
    };

    public static ThermalMode? FromVivoModeId(int id) => id switch
    {
        0 => ThermalMode.Standard,
        1 => ThermalMode.Whisper,
        2 => ThermalMode.Performance,
        3 => ThermalMode.FullSpeed,
        _ => null
    };

    public static ThermalMode? FromRogModeId(int id) => id switch
    {
        0 => ThermalMode.Standard,
        1 => ThermalMode.Performance,
        2 => ThermalMode.Whisper,
        3 => ThermalMode.FullSpeed,
        _ => null
    };

    /// <summary>
    /// Sets the firmware thermal profile, preferring Zenbook/VivoBook (0x00110019) on UX5406AA
    /// and falling back to ROG (0x00120075) if exposed by BIOS.
    /// </summary>
    public (bool Success, string Detail) SetThermalMode(ThermalMode mode)
    {
        if (!IsConnected)
            return (false, "ATKACPI not connected");

        if (IsSupported(AsusAcpiConstants.VivoBookThermalMode))
        {
            int vivoId = ToVivoModeId(mode);
            int res = DeviceSet(AsusAcpiConstants.VivoBookThermalMode, vivoId);
            if (res == 1)
                return (true, $"Zenbook 0x00110019 <= {vivoId} ({mode})");

            // If Full-Speed (3) is rejected by a BIOS revision, gracefully fall back to Performance (2).
            if (mode == ThermalMode.FullSpeed)
            {
                int fallback = DeviceSet(AsusAcpiConstants.VivoBookThermalMode, 2);
                if (fallback == 1)
                    return (true, "Full-Speed unsupported by BIOS; applied Performance (0x00110019 <= 2)");
            }
            return (false, $"Zenbook 0x00110019 rejected value {vivoId} (result={res})");
        }

        if (IsSupported(AsusAcpiConstants.RogThermalMode))
        {
            int rogId = ToRogModeId(mode);
            int res = DeviceSet(AsusAcpiConstants.RogThermalMode, rogId);
            if (res == 1)
                return (true, $"ASUS 0x00120075 <= {rogId} ({mode})");
            if (mode == ThermalMode.FullSpeed)
            {
                int fallback = DeviceSet(AsusAcpiConstants.RogThermalMode, 1);
                if (fallback == 1)
                    return (true, "Full-Speed unsupported by BIOS; applied Turbo (0x00120075 <= 1)");
            }
            return (false, $"ASUS 0x00120075 rejected value {rogId} (result={res})");
        }

        // Blind fallback write (some ASUS BIOS versions omit DSTS for 0x00110019 while accepting DEVS)
        int directVivo = DeviceSet(AsusAcpiConstants.VivoBookThermalMode, ToVivoModeId(mode));
        if (directVivo == 1)
            return (true, $"Zenbook 0x00110019 (direct) <= {ToVivoModeId(mode)}");

        int directRog = DeviceSet(AsusAcpiConstants.RogThermalMode, ToRogModeId(mode));
        if (directRog == 1)
            return (true, $"ASUS 0x00120075 (direct) <= {ToRogModeId(mode)}");

        return (false, "No thermal mode endpoint accepted the command");
    }

    public ThermalMode? GetThermalMode()
    {
        if (!IsConnected) return null;

        int vivo = DeviceGet(AsusAcpiConstants.VivoBookThermalMode);
        if (vivo >= 0)
            return FromVivoModeId(vivo & 0xFF);

        int rog = DeviceGet(AsusAcpiConstants.RogThermalMode);
        if (rog >= 0)
            return FromRogModeId(rog & 0xFF);

        return null;
    }

    /// <summary>
    /// Reads the raw unsigned 32-bit DSTS status word without subtracting 0x10000.
    /// Useful when bit 31 or upper status flags (e.g. bit 19 full-speed flag) are set by BIOS.
    /// </summary>
    public uint DeviceGetRawUInt32(uint deviceId)
    {
        if (!IsConnected) return 0;
        byte[] args = new byte[8];
        BitConverter.GetBytes(deviceId).CopyTo(args, 0);
        byte[] result = CallMethod(AsusAcpiConstants.MethodDsts, args, 16);
        return BitConverter.ToUInt32(result, 0);
    }

    /// <summary>
    /// Reads fan speed in RPM from ASUS ATKACPI (0x00110013 / 0x00110014).
    /// Supports both standard ASUS 100-RPM ticks (0..120 => 0..12000 RPM) and
    /// newer BIOS revisions that report direct raw RPM (121..15000).
    /// Returns null only if the endpoint is genuinely unsupported (presence bit 0x10000 clear or error code).
    /// </summary>
    public int? GetFanRpm(FanChannel channel)
    {
        if (!IsConnected) return null;
        uint endpoint = channel == FanChannel.SecondaryAux
            ? AsusAcpiConstants.AuxFanRpm
            : AsusAcpiConstants.CpuFanRpm;

        uint raw32 = DeviceGetRawUInt32(endpoint);
        return DecodeFanRpmUInt32(raw32);
    }

    /// <summary>
    /// Reads optional third/mid fan speed from ASUS ATKACPI (0x00110031).
    /// </summary>
    public int? GetMidFanRpm()
    {
        if (!IsConnected) return null;
        return DecodeFanRpmUInt32(DeviceGetRawUInt32(AsusAcpiConstants.MidFanRpm));
    }

    public int GetFanRpmRaw(FanChannel channel)
    {
        if (!IsConnected) return -1;
        uint endpoint = channel == FanChannel.SecondaryAux
            ? AsusAcpiConstants.AuxFanRpm
            : AsusAcpiConstants.CpuFanRpm;
        return DeviceGet(endpoint);
    }

    public uint GetFanRpmRawUInt32(uint endpoint) => DeviceGetRawUInt32(endpoint);

    /// <summary>
    /// Decodes a raw 32-bit DSTS word (before subtracting 0x10000).
    /// Presence bit 0x10000 must be set and error sentinels (0xFFFFFFFE / 0xFFFFFFFF) rejected.
    /// </summary>
    public static int? DecodeFanRpmUInt32(uint raw32)
    {
        if (raw32 == 0 || raw32 == 0xFFFFFFFFu || raw32 == 0xFFFFFFFEu)
            return null;
        if ((raw32 & 0x10000u) == 0)
            return null;

        int value = (int)(raw32 & 0xFFFFu);
        if (value == 0) return 0; // Fan stopped (0 RPM idle)
        if (value <= 120) return value * 100; // Standard ASUS 100-RPM ticks
        if (value <= 15000) return value; // Direct RPM reported by newer EC/BIOS
        return null;
    }

    public static int? DecodeFanRpmRaw(int raw)
    {
        if (raw < 0) return null;

        int value = raw & 0xFFFF;
        if (value == 0) return 0; // Fan stopped (0 RPM idle)
        if (value <= 120) return value * 100; // Standard ASUS 100-RPM ticks
        if (value <= 15000) return value; // Direct RPM reported by newer EC/BIOS
        return null;
    }

    /// <summary>
    /// Reads CPU temperature in °C from ASUS ACPI 0x00120094 (returns null if unsupported/out-of-range).
    /// </summary>
    public double? GetAcpiTemperature(bool secondary = false)
    {
        if (!IsConnected) return null;
        int val = DeviceGet(secondary ? AsusAcpiConstants.TempAux : AsusAcpiConstants.TempCpu);
        if (val <= 0 || val >= 125) return null;
        return val;
    }

    /// <summary>
    /// Reads the stock EC fan curve for a given mode from 0x00110024 / 0x00110025.
    /// </summary>
    public FanCurve? GetStockFanCurve(FanChannel channel, ThermalMode mode)
    {
        if (!IsConnected) return null;
        uint endpoint = channel == FanChannel.SecondaryAux
            ? AsusAcpiConstants.DevsAuxFanCurve
            : AsusAcpiConstants.DevsCpuFanCurve;

        // ASUS DSTS fan curve query uses 0=Standard, 1=Whisper, 2=Performance
        uint queryMode = mode switch
        {
            ThermalMode.Whisper => 1,
            ThermalMode.Performance or ThermalMode.FullSpeed => 2,
            _ => 0
        };

        byte[] raw = DeviceGetBuffer(endpoint, queryMode, 16);
        return FanCurve.FromAcpiBytes(raw);
    }

    /// <summary>
    /// Reads the firmware minimum safe fan curve floor (0x00110026 / 0x00110027) if supported.
    /// </summary>
    public FanCurve? GetFanFloor(FanChannel channel)
    {
        if (!IsConnected) return null;
        uint endpoint = channel == FanChannel.SecondaryAux
            ? AsusAcpiConstants.DevsAuxFanFloor
            : AsusAcpiConstants.DevsCpuFanFloor;

        byte[] raw = DeviceGetBuffer(endpoint, 0, 16);
        return FanCurve.FromAcpiBytes(raw);
    }

    /// <summary>
    /// Programs an 8-point custom fan curve via DEVS (0x00110024 / 0x00110025).
    /// Falls back to min/max fan range (0x00110022 / 0x00110023) if firmware rejects 16-byte curves.
    /// </summary>
    public (bool Success, bool UsedRangeFallback, string Detail) SetFanCurve(FanChannel channel, FanCurve curve)
    {
        if (!IsConnected)
            return (false, false, "ATKACPI not connected");

        byte[] payload = curve.ToAcpiBytes();
        uint curveEndpoint = channel == FanChannel.SecondaryAux
            ? AsusAcpiConstants.DevsAuxFanCurve
            : AsusAcpiConstants.DevsCpuFanCurve;

        int res = DeviceSet(curveEndpoint, payload);
        if (res == 1)
            return (true, false, $"Custom 8-point curve applied to {channel} (0x{curveEndpoint:X8})");

        // Fallback: try 2-byte min/max PWM range on 0x00110022 / 0x00110023
        uint rangeEndpoint = channel == FanChannel.SecondaryAux
            ? AsusAcpiConstants.DevsAuxFanRange
            : AsusAcpiConstants.DevsCpuFanRange;
        byte minPwm = (byte)(payload[8] * 255 / 100);
        byte maxPwm = (byte)(payload[15] * 255 / 100);
        int rangeRes = DeviceSet(rangeEndpoint, new[] { minPwm, maxPwm });
        if (rangeRes == 1)
            return (true, true, $"Firmware locked 8-point curve; applied min/max range [{payload[8]}%..{payload[15]}%] to 0x{rangeEndpoint:X8}");

        return (false, false, $"BIOS rejected custom fan curve on 0x{curveEndpoint:X8} (res={res}). Use Smart Thermal Mode Auto-Curving fallback.");
    }

    /// <summary>
    /// Reads 2026 ASUS fan hysteresis (0x00110034): (spinUpLag, spinDownLag).
    /// </summary>
    public (int Up, int Down)? GetFanHysteresis()
    {
        if (!IsConnected) return null;
        int val = DeviceGet(AsusAcpiConstants.FanHysteresis);
        if (val < 0) return null;
        return (val & 0xFF, (val >> 8) & 0xFF);
    }

    /// <summary>
    /// Writes 2026 ASUS dual-fan hysteresis (0x00110034) across both UX5406AA fan slots.
    /// </summary>
    public bool SetFanHysteresis(int up, int down)
    {
        if (!IsConnected) return false;
        byte clampedUp = (byte)Math.Clamp(up, 0, 15);
        byte clampedDown = (byte)Math.Clamp(down, 0, 15);

        byte[] payload = new byte[16];
        for (int slot = 0; slot < 2; slot++)
        {
            payload[slot * 4] = clampedUp;
            payload[slot * 4 + 1] = clampedDown;
        }
        return DeviceSet(AsusAcpiConstants.FanHysteresis, payload) == 1;
    }

    /// <summary>
    /// Sets ASUS battery health charge cap (0x00120057), clamped safely to [40..100]%.
    /// </summary>
    public bool SetBatteryChargeLimit(int percent)
    {
        if (!IsConnected) return false;
        int clamped = Math.Clamp(percent, 40, 100);
        return DeviceSet(AsusAcpiConstants.BatteryChargeLimit, clamped) == 1;
    }

    public int? GetBatteryChargeLimit()
    {
        if (!IsConnected) return null;
        int val = DeviceGet(AsusAcpiConstants.BatteryChargeLimit);
        if (val < 40 || val > 100) return null;
        return val;
    }

    /// <summary>
    /// Sets ASUS ACPI CPU PL1 (SPL, 0x001200A3) and PL2 (sPPT, 0x001200A0) if exposed by BIOS.
    /// </summary>
    public (bool Pl1Ok, bool Pl2Ok) SetCpuPowerLimits(int pl1Watts, int pl2Watts)
    {
        if (!IsConnected) return (false, false);

        int safePl1 = Math.Clamp(pl1Watts, Ux5406AaHardwareSpecs.SafeMinPl1Watts, Ux5406AaHardwareSpecs.SafeMaxPl1Watts);
        int safePl2 = Math.Clamp(Math.Max(pl2Watts, safePl1), Ux5406AaHardwareSpecs.SafeMinPl2Watts, Ux5406AaHardwareSpecs.SafeMaxPl2Watts);

        bool pl1Ok = DeviceSet(AsusAcpiConstants.PptSplPl1, safePl1) == 1;
        bool pl2Ok = DeviceSet(AsusAcpiConstants.PptSpptPl2, safePl2) == 1;
        return (pl1Ok, pl2Ok);
    }

    /// <summary>
    /// Probes all relevant UX5406AA ATKACPI endpoints safely (read-only DSTS calls).
    /// </summary>
    public HardwareCapabilities ProbeCapabilities(string systemModel, string processorName, string biosVersion)
    {
        ClearSupportCache();
        var caps = new HardwareCapabilities
        {
            AcpiConnected = IsConnected,
            IsSimulated = IsSimulated,
            SystemModel = systemModel,
            ProcessorName = processorName,
            BiosVersion = biosVersion
        };

        if (!IsConnected) return caps;

        caps.SupportsVivoThermalMode = IsSupported(AsusAcpiConstants.VivoBookThermalMode);
        caps.SupportsRogThermalMode = IsSupported(AsusAcpiConstants.RogThermalMode);
        caps.SupportsPrimaryFanRpm = GetFanRpm(FanChannel.PrimaryCpu) is not null;
        caps.SupportsSecondaryFanRpm = GetFanRpm(FanChannel.SecondaryAux) is not null;
        caps.SupportsMidFanRpm = GetMidFanRpm() is not null;
        caps.RawAcpiFan1UInt = DeviceGetRawUInt32(AsusAcpiConstants.CpuFanRpm);
        caps.RawAcpiFan2UInt = DeviceGetRawUInt32(AsusAcpiConstants.AuxFanRpm);
        caps.RawAcpiMidFanUInt = DeviceGetRawUInt32(AsusAcpiConstants.MidFanRpm);
        caps.SupportsCustomCpuFanCurve = GetStockFanCurve(FanChannel.PrimaryCpu, ThermalMode.Standard) is not null
                                         || IsSupported(AsusAcpiConstants.DevsCpuFanCurve);
        caps.SupportsCustomAuxFanCurve = GetStockFanCurve(FanChannel.SecondaryAux, ThermalMode.Standard) is not null
                                         || IsSupported(AsusAcpiConstants.DevsAuxFanCurve);
        caps.SupportsFanRangeControl = IsSupported(AsusAcpiConstants.DevsCpuFanRange);
        caps.SupportsFanHysteresis = GetFanHysteresis() is not null;
        caps.SupportsAcpiCpuTemp = GetAcpiTemperature(false) is not null;
        caps.SupportsBatteryLimit = IsSupported(AsusAcpiConstants.BatteryChargeLimit);
        caps.SupportsAcpiPl1 = IsSupported(AsusAcpiConstants.PptSplPl1);
        caps.SupportsAcpiPl2 = IsSupported(AsusAcpiConstants.PptSpptPl2);
        caps.SupportsAcpiFppt = IsSupported(AsusAcpiConstants.PptFppt);
        caps.SupportsIntelCoreConfig = IsSupported(AsusAcpiConstants.IntelCoresConfig);

        return caps;
    }

    /// <summary>
    /// Scans the ASUS ATKACPI endpoint table (0x00000000..0x001600FF) via read-only DSTS
    /// to map all exposed firmware controls on the user's specific UX5406AA BIOS revision.
    /// </summary>
    public IReadOnlyList<AcpiScanEntry> ScanEndpoints(
        bool fullRange = false,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var entries = new List<AcpiScanEntry>();
        if (!IsConnected) return entries;

        IEnumerable<uint> idsToScan;
        int total;

        if (!fullRange)
        {
            // Targeted high-value ASUS scan: all known endpoints + thermal/fan/power pages (0x0011, 0x0012)
            var list = new List<uint>();
            var seen = new HashSet<uint>();
            foreach (uint k in AsusAcpiConstants.KnownEndpoints.Keys)
                if (seen.Add(k)) list.Add(k);

            foreach (uint page in new uint[] { 0x00110000, 0x00120000 })
            {
                for (uint j = 0; j <= 0xFF; j++)
                {
                    uint id = page + j;
                    if (seen.Add(id)) list.Add(id);
                }
            }
            list.Sort();
            idsToScan = list;
            total = list.Count;
        }
        else
        {
            var list = new List<uint>(23 * 256);
            for (uint page = 0x00000000; page <= 0x00160000; page += 0x00010000)
                for (uint j = 0; j <= 0xFF; j++)
                    list.Add(page + j);
            idsToScan = list;
            total = list.Count;
        }

        int index = 0;
        foreach (uint id in idsToScan)
        {
            cancellationToken.ThrowIfCancellationRequested();
            index++;
            if (index % 32 == 0 || index == total)
                progress?.Report(index * 100 / Math.Max(1, total));

            byte[] buf = DeviceGetLarge(id, extraIn: 8, outSize: 32);
            uint head = BitConverter.ToUInt32(buf, 0);
            bool hasExtra = false;
            for (int k = 4; k < buf.Length; k++)
            {
                if (buf[k] != 0)
                {
                    hasExtra = true;
                    break;
                }
            }

            if (head == 0 && !hasExtra) continue;

            (string name, string category) = AsusAcpiConstants.KnownEndpoints.TryGetValue(id, out var info)
                ? info
                : ("Undocumented ACPI Endpoint", $"Page 0x{id >> 16:X2}");

            int? scalar = (!hasExtra && (head & 0x10000) != 0) ? (int)(head - 0x10000) : null;
            string summary = DecodeScanSummary(id, scalar, buf);

            entries.Add(new AcpiScanEntry(id, name, category, scalar, buf, summary));
        }

        return entries;
    }

    private static string DecodeScanSummary(uint id, int? scalar, byte[] buf)
    {
        if (scalar.HasValue)
        {
            int v = scalar.Value;
            return id switch
            {
                AsusAcpiConstants.VivoBookThermalMode => $"0x{v:X4} ({FromVivoModeId(v & 0xFF)?.ToString() ?? "Custom"})",
                AsusAcpiConstants.RogThermalMode => $"0x{v:X4} ({FromRogModeId(v & 0xFF)?.ToString() ?? "Custom"})",
                AsusAcpiConstants.CpuFanRpm or AsusAcpiConstants.AuxFanRpm => $"{(v & 0xFFFF) * 100} RPM (raw {v})",
                AsusAcpiConstants.TempCpu or AsusAcpiConstants.TempAux => $"{v} °C",
                AsusAcpiConstants.BatteryChargeLimit => $"{v}%",
                AsusAcpiConstants.FanHysteresis => $"Up={v & 0xFF}, Down={(v >> 8) & 0xFF}",
                AsusAcpiConstants.PptSplPl1 or AsusAcpiConstants.PptSpptPl2 or AsusAcpiConstants.PptFppt => $"{v} W",
                AsusAcpiConstants.IntelCoresConfig or AsusAcpiConstants.IntelCoresMax or AsusAcpiConstants.IntelCoresMin
                    => $"E-cores={(v >> 8) & 0xFF}, P-cores={v & 0xFF}",
                _ => $"0x{v:X4} ({v})"
            };
        }

        return "BUF " + BitConverter.ToString(buf, 0, Math.Min(16, buf.Length));
    }

    public void Dispose()
    {
        _transport.Dispose();
    }
}
