using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Controls;

/// <summary>
/// Interactive GDI+ 8-point fan curve editor with crisp Light &amp; Dark theme rendering,
/// live CPU temperature crosshair, monotonic safety enforcement, and optional firmware floor overlay.
/// </summary>
public sealed class FanCurveCanvas : Control, IThemable
{
    private const int PadLeft = 52;
    private const int PadRight = 22;
    private const int PadTop = 22;
    private const int PadBottom = 38;

    private FanCurve _curve = FanCurve.CreateBalancedDefault();
    private FanCurve? _floorCurve;
    private double? _liveTempC;
    private int _dragIndex = -1;
    private int _hoverIndex = -1;

    public bool IsSecondaryFan { get; set; }
    public string CurveTitle { get; set; } = "Primary Fan";

    public event EventHandler<FanCurve>? CurveChanged;

    public FanCurve Curve
    {
        get => _curve;
        set
        {
            _curve = value.Clone();
            Invalidate();
        }
    }

    public FanCurve? FirmwareFloor
    {
        get => _floorCurve;
        set
        {
            _floorCurve = value?.Clone();
            Invalidate();
        }
    }

    public double? LiveTemperatureC
    {
        get => _liveTempC;
        set
        {
            _liveTempC = value;
            Invalidate();
        }
    }

    public FanCurveCanvas()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.BgInput;
        Cursor = Cursors.Cross;
        MinimumSize = new Size(360, 240);
    }

    public void ApplyTheme()
    {
        BackColor = Theme.BgInput;
        Invalidate();
    }

    private Color ActiveLineColor => IsSecondaryFan ? Theme.AccentViolet : Theme.AccentCyan;

    private RectangleF PlotRect => new(
        PadLeft,
        PadTop,
        Math.Max(40, Width - PadLeft - PadRight),
        Math.Max(40, Height - PadTop - PadBottom));

    private PointF ToScreen(double tempC, double dutyPct)
    {
        var r = PlotRect;
        float x = r.Left + (float)((tempC - FanCurve.MinTempC) / (FanCurve.MaxTempC - FanCurve.MinTempC)) * r.Width;
        float y = r.Bottom - (float)(dutyPct / 100.0) * r.Height;
        return new PointF(x, y);
    }

    private (byte TempC, byte DutyPct) FromScreen(Point p)
    {
        var r = PlotRect;
        double tx = Math.Clamp((p.X - r.Left) / r.Width, 0.0, 1.0);
        double dy = Math.Clamp((r.Bottom - p.Y) / r.Height, 0.0, 1.0);
        byte temp = (byte)Math.Round(FanCurve.MinTempC + tx * (FanCurve.MaxTempC - FanCurve.MinTempC));
        byte duty = (byte)Math.Round(dy * 100.0);
        return (temp, duty);
    }

    private int HitTestPoint(Point mouse)
    {
        for (int i = 0; i < FanCurve.PointCount; i++)
        {
            var pt = _curve.Points[i];
            var sp = ToScreen(pt.TemperatureC, pt.DutyPercent);
            float dx = mouse.X - sp.X;
            float dy = mouse.Y - sp.Y;
            if (dx * dx + dy * dy <= 169) // 13px hit radius
                return i;
        }
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _dragIndex = HitTestPoint(e.Location);
            if (_dragIndex >= 0)
            {
                Capture = true;
                Invalidate();
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragIndex >= 0 && e.Button == MouseButtons.Left)
        {
            var (rawTemp, rawDuty) = FromScreen(e.Location);
            byte minT = _dragIndex == 0
                ? FanCurve.MinTempC
                : (byte)(_curve.Points[_dragIndex - 1].TemperatureC + 2);
            byte maxT = _dragIndex == FanCurve.PointCount - 1
                ? FanCurve.MaxTempC
                : (byte)(_curve.Points[_dragIndex + 1].TemperatureC - 2);
            byte minD = _dragIndex == 0 ? (byte)0 : _curve.Points[_dragIndex - 1].DutyPercent;
            byte maxD = _dragIndex == FanCurve.PointCount - 1 ? (byte)100 : _curve.Points[_dragIndex + 1].DutyPercent;

            byte t = Math.Clamp(rawTemp, minT, Math.Max(minT, maxT));
            byte d = Math.Clamp(rawDuty, minD, Math.Max(minD, maxD));

            _curve.Points[_dragIndex] = new FanCurvePoint(t, d);
            Invalidate();
            CurveChanged?.Invoke(this, _curve.Clone());
            return;
        }

        int hit = HitTestPoint(e.Location);
        if (hit != _hoverIndex)
        {
            _hoverIndex = hit;
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Cross;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_dragIndex >= 0)
        {
            _dragIndex = -1;
            Capture = false;
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using var clear = new SolidBrush(Parent?.BackColor ?? Theme.BgCard);
        g.FillRectangle(clear, ClientRectangle);

        var frame = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        using var framePath = Theme.CreateRoundedRect(frame, 8);
        using var bgBrush = new SolidBrush(Theme.BgInput);
        using var borderPen = new Pen(Theme.Border, 1f);
        g.FillPath(bgBrush, framePath);
        g.DrawPath(borderPen, framePath);

        var plot = PlotRect;
        Color lineColor = ActiveLineColor;

        // Gridlines & crisp axis labels
        using var gridPen = new Pen(Theme.GridLine, 1f);
        using var axisBrush = new SolidBrush(Theme.TextSecondary);

        for (int duty = 0; duty <= 100; duty += 20)
        {
            float y = ToScreen(FanCurve.MinTempC, duty).Y;
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            g.DrawString($"{duty}%", Theme.FontSmall, axisBrush, new PointF(6, y - 8));
        }

        for (int temp = 30; temp <= 100; temp += 10)
        {
            float x = ToScreen(temp, 0).X;
            g.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
            g.DrawString($"{temp}°C", Theme.FontSmall, axisBrush, new PointF(x - 16, plot.Bottom + 8));
        }

        // Optional firmware floor dashed overlay
        if (_floorCurve is not null)
        {
            var floorPts = _floorCurve.Points.Select(p => ToScreen(p.TemperatureC, p.DutyPercent)).ToArray();
            using var floorPen = new Pen(Color.FromArgb(145, Theme.AccentAmber), 1.6f) { DashStyle = DashStyle.Dash };
            g.DrawLines(floorPen, floorPts);
        }

        // Curve gradient fill & main line
        var screenPts = _curve.Points.Select(p => ToScreen(p.TemperatureC, p.DutyPercent)).ToArray();
        var poly = new PointF[screenPts.Length + 2];
        poly[0] = new PointF(screenPts[0].X, plot.Bottom);
        Array.Copy(screenPts, 0, poly, 1, screenPts.Length);
        poly[^1] = new PointF(screenPts[^1].X, plot.Bottom);

        using (var fillBrush = new LinearGradientBrush(
            new PointF(0, plot.Top),
            new PointF(0, plot.Bottom),
            Color.FromArgb(Theme.IsDark ? 72 : 55, lineColor),
            Color.FromArgb(4, lineColor)))
        {
            g.FillPolygon(fillBrush, poly);
        }

        using (var linePen = new Pen(lineColor, 2.6f))
        {
            g.DrawLines(linePen, screenPts);
        }

        // Live CPU temperature crosshair
        if (_liveTempC.HasValue)
        {
            double t = Math.Clamp(_liveTempC.Value, FanCurve.MinTempC, FanCurve.MaxTempC);
            double duty = _curve.EvaluateDuty(t);
            var lp = ToScreen(t, duty);

            using var crossPen = new Pen(Color.FromArgb(170, Theme.AccentAmber), 1.4f) { DashStyle = DashStyle.Dot };
            g.DrawLine(crossPen, lp.X, plot.Top, lp.X, plot.Bottom);

            using var glow = new SolidBrush(Color.FromArgb(80, Theme.AccentAmber));
            using var core = new SolidBrush(Theme.AccentAmber);
            g.FillEllipse(glow, lp.X - 9, lp.Y - 9, 18, 18);
            g.FillEllipse(core, lp.X - 4.5f, lp.Y - 4.5f, 9, 9);
        }

        // Draggable control nodes
        for (int i = 0; i < screenPts.Length; i++)
        {
            bool active = i == _dragIndex || i == _hoverIndex;
            float r = active ? 7f : 5.5f;
            var sp = screenPts[i];

            if (active)
            {
                using var halo = new SolidBrush(Color.FromArgb(75, lineColor));
                g.FillEllipse(halo, sp.X - 12, sp.Y - 12, 24, 24);
            }

            using var dotBg = new SolidBrush(Theme.BgCard);
            using var dotPen = new Pen(active ? Theme.TextPrimary : lineColor, 2.4f);
            g.FillEllipse(dotBg, sp.X - r, sp.Y - r, r * 2, r * 2);
            g.DrawEllipse(dotPen, sp.X - r, sp.Y - r, r * 2, r * 2);
        }

        // Floating tooltip
        int tipIdx = _dragIndex >= 0 ? _dragIndex : _hoverIndex;
        if (tipIdx >= 0)
        {
            var pt = _curve.Points[tipIdx];
            var sp = screenPts[tipIdx];
            string tip = $"{pt.TemperatureC}°C → {pt.DutyPercent}%";
            var sz = g.MeasureString(tip, Theme.FontSmall);
            float tx = Math.Clamp(sp.X - sz.Width / 2f, plot.Left + 4, plot.Right - sz.Width - 12);
            float ty = Math.Max(plot.Top + 4, sp.Y - sz.Height - 18);
            var tipRect = new Rectangle((int)tx - 6, (int)ty - 3, (int)sz.Width + 12, (int)sz.Height + 6);
            using var tipPath = Theme.CreateRoundedRect(tipRect, 5);
            using var tipBg = new SolidBrush(Theme.TooltipBg);
            using var tipBorder = new Pen(lineColor, 1.2f);
            using var tipText = new SolidBrush(Theme.TextPrimary);
            g.FillPath(tipBg, tipPath);
            g.DrawPath(tipBorder, tipPath);
            g.DrawString(tip, Theme.FontSmall, tipText, new PointF(tx, ty));
        }

        // Top-left title badge
        using var titleBrush = new SolidBrush(Theme.TextPrimary);
        g.DrawString(CurveTitle, Theme.FontSubheading, titleBrush, new PointF(plot.Left + 8, plot.Top + 2));
    }
}
