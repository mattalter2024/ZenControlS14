using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZenControlS14.App.UI.Controls;

/// <summary>
/// Smooth real-time dual-series telemetry chart plotting CPU Temperature (°C) and Fan RPM
/// with crisp Light &amp; Dark mode readability.
/// </summary>
public sealed class TelemetryChart : Control, IThemable
{
    private const int MaxSamples = 60;
    private readonly Queue<double> _tempHistory = new();
    private readonly Queue<double> _rpmHistory = new();

    public TelemetryChart()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.BgCard;
        MinimumSize = new Size(320, 180);
    }

    public void ApplyTheme()
    {
        BackColor = Theme.BgCard;
        Invalidate();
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

        using var clear = new SolidBrush(Parent?.BackColor ?? Theme.BgWindow);
        g.FillRectangle(clear, ClientRectangle);

        var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        using var framePath = Theme.CreateRoundedRect(rect, 10);
        using var bg = new SolidBrush(Theme.BgCard);
        using var border = new Pen(Theme.Border, 1f);
        g.FillPath(bg, framePath);
        g.DrawPath(border, framePath);

        using var titleBrush = new SolidBrush(Theme.TextPrimary);
        using var axisBrush = new SolidBrush(Theme.TextSecondary);
        g.DrawString("Live Thermal & Fan History", Theme.FontHeading, titleBrush, new PointF(16, 12));

        float legendX = Math.Max(260, Width - 255);
        DrawLegendDot(g, Theme.AccentAmber, "CPU Temp (°C)", legendX, 15);
        DrawLegendDot(g, Theme.AccentCyan, "Fan 1 (RPM)", legendX + 128, 15);

        var plot = new RectangleF(50, 44, Math.Max(40, Width - 70), Math.Max(40, Height - 64));

        // Gridlines (25°C..100°C)
        using var gridPen = new Pen(Theme.GridLine, 1f);
        for (int t = 25; t <= 100; t += 25)
        {
            float y = plot.Bottom - (float)((t - 25.0) / 75.0) * plot.Height;
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            g.DrawString($"{t}°C", Theme.FontSmall, axisBrush, new PointF(8, y - 8));
        }

        if (_tempHistory.Count < 2)
        {
            g.DrawString("Collecting sensor telemetry...", Theme.FontBody, axisBrush, new PointF(plot.Left + 10, plot.Top + 14));
            return;
        }

        var temps = _tempHistory.ToArray();
        var rpms = _rpmHistory.ToArray();

        DrawSeries(g, plot, rpms, 0, 6000, Theme.AccentCyan, fillAlpha: Theme.IsDark ? 38 : 30);
        DrawSeries(g, plot, temps, 25, 100, Theme.AccentAmber, fillAlpha: Theme.IsDark ? 48 : 38);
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

        using var pen = new Pen(color, 2.3f);
        g.DrawLines(pen, pts);
    }

    private static void DrawLegendDot(Graphics g, Color c, string text, float x, float y)
    {
        using var b = new SolidBrush(c);
        using var tb = new SolidBrush(Theme.TextSecondary);
        g.FillEllipse(b, x, y + 4, 8, 8);
        g.DrawString(text, Theme.FontSmall, tb, new PointF(x + 12, y));
    }
}
