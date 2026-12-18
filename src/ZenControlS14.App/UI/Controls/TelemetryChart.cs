using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZenControlS14.App.UI.Controls;

/// <summary>
/// DPI-scaled real-time dual-series telemetry chart plotting CPU Temperature (°C) and Fan RPM.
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
        using var framePath = Theme.CreateRoundedRect(rect, Dpi.Scale(8, this));
        using var bg = new SolidBrush(Theme.BgCard);
        using var border = new Pen(Theme.Border, 1f);
        g.FillPath(bg, framePath);
        g.DrawPath(border, framePath);

        int pad = Dpi.Scale(14, this);
        TextRenderer.DrawText(g, "Live Thermal & Fan History", Theme.FontHeading, new Point(pad, pad), Theme.TextPrimary);

        // Right-aligned dynamic legend (never overlaps title at 200% DPI)
        string leg1 = "CPU Temp (°C)";
        string leg2 = "Fan 1 (RPM)";
        var sz1 = TextRenderer.MeasureText(g, leg1, Theme.FontSmall);
        var sz2 = TextRenderer.MeasureText(g, leg2, Theme.FontSmall);
        int dotSz = Dpi.Scale(8, this);
        int dotGap = Dpi.Scale(5, this);
        int itemGap = Dpi.Scale(14, this);

        int leg2X = Width - pad - sz2.Width - dotSz - dotGap;
        int leg1X = leg2X - itemGap - sz1.Width - dotSz - dotGap;
        int legY = pad + Dpi.Scale(2, this);
        if (leg1X > Dpi.Scale(200, this))
        {
            DrawLegendDot(g, Theme.AccentAmber, leg1, leg1X, legY, dotSz, dotGap, sz1.Height);
            DrawLegendDot(g, Theme.AccentCyan, leg2, leg2X, legY, dotSz, dotGap, sz2.Height);
        }

        int plotLeft = Dpi.Scale(54, this);
        int plotTop = Dpi.Scale(46, this);
        int plotRight = Dpi.Scale(18, this);
        int plotBottom = Dpi.Scale(18, this);
        var plot = new RectangleF(plotLeft, plotTop, Math.Max(40, Width - plotLeft - plotRight), Math.Max(40, Height - plotTop - plotBottom));

        using var gridPen = new Pen(Theme.GridLine, 1f);
        for (int t = 25; t <= 100; t += 25)
        {
            float y = plot.Bottom - (float)((t - 25.0) / 75.0) * plot.Height;
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            string lbl = $"{t}°C";
            var sz = TextRenderer.MeasureText(g, lbl, Theme.FontSmall);
            TextRenderer.DrawText(g, lbl, Theme.FontSmall, new Point((int)plot.Left - sz.Width - Dpi.Scale(4, this), (int)y - sz.Height / 2), Theme.TextSecondary);
        }

        if (_tempHistory.Count < 2)
        {
            TextRenderer.DrawText(g, "Collecting sensor telemetry...", Theme.FontBody, new Point((int)plot.Left + Dpi.Scale(10, this), (int)plot.Top + Dpi.Scale(12, this)), Theme.TextSecondary);
            return;
        }

        var temps = _tempHistory.ToArray();
        var rpms = _rpmHistory.ToArray();

        DrawSeries(g, plot, rpms, 0, 6000, Theme.AccentCyan, fillAlpha: Theme.IsDark ? 38 : 28);
        DrawSeries(g, plot, temps, 25, 100, Theme.AccentAmber, fillAlpha: Theme.IsDark ? 48 : 36);
    }

    private void DrawSeries(Graphics g, RectangleF plot, double[] values, double minVal, double maxVal, Color color, int fillAlpha)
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

        using var pen = new Pen(color, Dpi.ScaleF(2.2f, this));
        g.DrawLines(pen, pts);
    }

    private static void DrawLegendDot(Graphics g, Color c, string text, int x, int y, int dotSz, int gap, int textH)
    {
        using var b = new SolidBrush(c);
        g.FillEllipse(b, x, y + Math.Max(0, (textH - dotSz) / 2), dotSz, dotSz);
        TextRenderer.DrawText(g, text, Theme.FontSmall, new Point(x + dotSz + gap, y), Theme.TextSecondary);
    }
}
