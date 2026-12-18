namespace ZenControlS14.Core.Models;

/// <summary>
/// Represents a single control point on an 8-point ASUS EC fan curve.
/// </summary>
public readonly record struct FanCurvePoint(byte TemperatureC, byte DutyPercent);

/// <summary>
/// An 8-point ASUS ATKACPI fan curve (8 temperature points in °C + 8 duty % points).
/// </summary>
public sealed class FanCurve
{
    public const int PointCount = 8;
    public const byte MinTempC = 30;
    public const byte MaxTempC = 100;

    public FanCurvePoint[] Points { get; set; }

    public FanCurve()
    {
        Points = CreateBalancedDefault().Points;
    }

    public FanCurve(FanCurvePoint[] points)
    {
        if (points.Length != PointCount)
            throw new ArgumentException($"ASUS fan curves require exactly {PointCount} points.", nameof(points));
        Points = (FanCurvePoint[])points.Clone();
        Normalize();
    }

    /// <summary>
    /// Ensures temperatures are strictly increasing within [30..100] °C and duty is clamped to [0..100] %.
    /// </summary>
    public void Normalize()
    {
        if (Points.Length != PointCount)
            throw new InvalidOperationException($"Expected {PointCount} points.");

        Array.Sort(Points, (a, b) => a.TemperatureC.CompareTo(b.TemperatureC));

        byte prevTemp = 0;
        byte prevDuty = 0;
        for (int i = 0; i < PointCount; i++)
        {
            byte maxAllowedTemp = (byte)(MaxTempC - (PointCount - 1 - i));
            byte minAllowedTemp = i == 0 ? MinTempC : (byte)Math.Min(maxAllowedTemp, prevTemp + 1);
            byte t = Math.Clamp(Points[i].TemperatureC, minAllowedTemp, maxAllowedTemp);
            byte d = Math.Clamp(Points[i].DutyPercent, (byte)0, (byte)100);
            if (d < prevDuty)
                d = prevDuty;

            Points[i] = new FanCurvePoint(t, d);
            prevTemp = t;
            prevDuty = d;
        }
    }

    /// <summary>
    /// Serializes to the 16-byte ATKACPI DEVS payload: [T0..T7, D0..D7].
    /// </summary>
    public byte[] ToAcpiBytes()
    {
        Normalize();
        byte[] payload = new byte[16];
        for (int i = 0; i < PointCount; i++)
        {
            payload[i] = Points[i].TemperatureC;
            payload[i + PointCount] = Points[i].DutyPercent;
        }
        return payload;
    }

    /// <summary>
    /// Parses a 16-byte ATKACPI DSTS curve response. Returns null if empty/all-zero.
    /// </summary>
    public static FanCurve? FromAcpiBytes(ReadOnlySpan<byte> data)
    {
        if (data.Length < 16) return null;

        bool allZero = true;
        for (int i = 0; i < 16; i++)
        {
            if (data[i] != 0)
            {
                allZero = false;
                break;
            }
        }
        if (allZero) return null;

        var pts = new FanCurvePoint[PointCount];
        byte prev = 0;
        for (int i = 0; i < PointCount; i++)
        {
            byte t = data[i];
            if (t <= prev) t = (byte)Math.Min(100, prev + 5);
            if (t < MinTempC) t = (byte)Math.Min(100, MinTempC + i * 5);
            byte d = Math.Clamp(data[i + PointCount], (byte)0, (byte)100);
            pts[i] = new FanCurvePoint(t, d);
            prev = t;
        }

        return new FanCurve(pts);
    }

    /// <summary>
    /// Linearly interpolates the target duty % for a given temperature °C.
    /// </summary>
    public double EvaluateDuty(double tempC)
    {
        if (tempC <= Points[0].TemperatureC) return Points[0].DutyPercent;
        if (tempC >= Points[^1].TemperatureC) return Points[^1].DutyPercent;

        for (int i = 0; i < PointCount - 1; i++)
        {
            var p0 = Points[i];
            var p1 = Points[i + 1];
            if (tempC >= p0.TemperatureC && tempC <= p1.TemperatureC)
            {
                double span = Math.Max(1, p1.TemperatureC - p0.TemperatureC);
                double frac = (tempC - p0.TemperatureC) / span;
                return p0.DutyPercent + frac * (p1.DutyPercent - p0.DutyPercent);
            }
        }

        return Points[^1].DutyPercent;
    }

    public FanCurve Clone() => new((FanCurvePoint[])Points.Clone());

    public static FanCurve CreateWhisperDefault() => new([
        new(35, 0), new(45, 0), new(55, 10), new(65, 22),
        new(72, 34), new(80, 48), new(88, 65), new(95, 85)
    ]);

    public static FanCurve CreateBalancedDefault() => new([
        new(35, 0), new(45, 12), new(55, 22), new(65, 35),
        new(72, 48), new(80, 62), new(88, 78), new(95, 95)
    ]);

    public static FanCurve CreateCoolDefault() => new([
        new(35, 15), new(45, 25), new(55, 38), new(65, 52),
        new(72, 66), new(80, 80), new(88, 92), new(95, 100)
    ]);

    public static FanCurve CreateMaxAirflowDefault() => new([
        new(35, 35), new(45, 50), new(55, 65), new(65, 78),
        new(72, 88), new(80, 95), new(88, 100), new(95, 100)
    ]);
}
