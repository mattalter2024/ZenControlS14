using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZenControlS14.App.UI.Controls;

/// <summary>
/// Smooth real-time dual-series telemetry chart plotting CPU Temperature (°C) and Fan RPM.
/// </summary>
public sealed class TelemetryChart : Control
{
    private const int MaxSamples = 60;
    private readonly Queue<double> _tempHistory = new();
    private readonly Queue<double> _rpmHistory = new();

    public TelemetryChart()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.BgCard;
        MinimumSize = new Size(300, 140);
    }

    public void PushSample(double? cpuTempC, int? fanRpm)
    {
        _tempHistory.Enqueue(cpuTempC ?? 0);
        _rpmHistory.Enqueue(fanRpm ?? 0);

        while (_tempHistory.Count > MaxSamples) _tempHistory.Dequeue();
        while (_rpmHistory.Count > MaxSamples) _rpmHistory.Dequeue();

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var framePath = Theme.CreateRoundedRect(rect, 10);
        using var bg = new SolidBrush(Theme.BgCard);
        using var border = new Pen(Theme.Border, 1f);
        g.FillPath(bg, framePath);
        g.DrawPath(border, framePath);

        // Header & Legend
        using var titleBrush = new SolidBrush(Theme.TextPrimary);
        using var mutedBrush = new SolidBrush(Theme.TextMuted);
        g.DrawString("Live Thermal & Fan History", Theme.FontSubheading, titleBrush, new PointF(14, 10));

        float legendX = Width - 210;
        DrawLegendDot(g, Theme.AccentAmber, "CPU Temp (°C)", legendX, 13);
        DrawLegendDot(g, Theme.AccentCyan, "Fan 1 (RPM)", legendX + 106, 13);

        var plot = new RectangleF(42, 36, Math.Max(40, Width - 58), Math.Max(40, Height - 54));

        // Gridlines (25°C..100°C)
        using var gridPen = new Pen(Color.FromArgb(32, 38, 48), 1f);
        for (int t = 25; t <= 100; t += 25)
        {
            float y = plot.Bottom - (float)((t - 25.0) / 75.0) * plot.Height;
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            g.DrawString($"{t}°", Theme.FontSmall, mutedBrush, new PointF(10, y - 7));
        }

        if (_tempHistory.Count < 2)
        {
            g.DrawString("Collecting sensor telemetry...", Theme.FontSmall, mutedBrush, new PointF(plot.Left + 8, plot.Top + 12));
            return;
        }

        var temps = _tempHistory.ToArray();
        var rpms = _rpmHistory.ToArray();

        DrawSeries(g, plot, rpms, 0, 6000, Theme.AccentCyan, fillAlpha: 34);
        DrawSeries(g, plot, temps, 25, 100, Theme.AccentAmber, fillAlpha: 42);
    }

    private static void DrawSeries(Graphics g, RectangleF plot, double[] values, double minVal, double maxVal, Color color, int fillAlpha)
    {
        var pts = new PointF[values.Length];
        float stepX = plot.Width / Math.Max(1, MaxSamples - 1);
        float startX = plot.Right - stepX * (values.Length - 1);

        for (int i = 0; i < values.Length; i++)
        {
            double norm = Math.Clamp((values[i] - minVal) / (maxVal - minVal), 0.0, 1.0);
            float x = startX + i * stepX;
            float y = plot.Bottom - (float)norm * plot.Height;
            pts[i] = new PointF(x, y);
        }

        var poly = new PointF[pts.Length + 2];
        poly[0] = new PointF(pts[0].X, plot.Bottom);
        Array.Copy(pts, 0, poly, 1, pts.Length);
        poly[^1] = new PointF(pts[^1].X, plot.Bottom);

        using var fill = new LinearGradientBrush(
            new PointF(0, plot.Top),
            new PointF(0, plot.Bottom),
            Color.FromArgb(fillAlpha, color),
            Color.FromArgb(0, color));
        g.FillPolygon(fill, poly);

        using var pen = new Pen(color, 2f);
        g.DrawLines(pen, pts);
    }

    private static void DrawLegendDot(Graphics g, Color c, string text, float x, float y)
    {
        using var b = new SolidBrush(c);
        using var tb = new SolidBrush(Theme.TextSecondary);
        g.FillEllipse(b, x, y + 3, 7, 7);
        g.DrawString(text, Theme.FontSmall, tb, new PointF(x + 11, y));
    }
}
