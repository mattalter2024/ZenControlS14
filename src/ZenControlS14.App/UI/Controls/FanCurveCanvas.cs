using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Controls;

/// <summary>
/// DPI-scaled interactive GDI+ 8-point fan curve editor with crisp Light &amp; Dark theme rendering,
/// live CPU temperature crosshair, monotonic safety enforcement, and optional firmware floor overlay.
/// </summary>
public sealed class FanCurveCanvas : Control, IThemable
{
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
        MinimumSize = new Size(340, 220);
    }

    public void ApplyTheme()
    {
        BackColor = Theme.BgInput;
        Invalidate();
    }

    private Color ActiveLineColor => IsSecondaryFan ? Theme.AccentViolet : Theme.AccentCyan;

    private RectangleF PlotRect
    {
        get
        {
            int padLeft = Dpi.Scale(54, this);
            int padRight = Dpi.Scale(22, this);
            int padTop = Dpi.Scale(34, this);
            int padBottom = Dpi.Scale(36, this);
            return new RectangleF(
                padLeft,
                padTop,
                Math.Max(40, Width - padLeft - padRight),
                Math.Max(40, Height - padTop - padBottom));
        }
    }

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
        float hitRadius = Dpi.ScaleF(13f, this);
        float hitSq = hitRadius * hitRadius;
        for (int i = 0; i < FanCurve.PointCount; i++)
        {
            var pt = _curve.Points[i];
            var sp = ToScreen(pt.TemperatureC, pt.DutyPercent);
            float dx = mouse.X - sp.X;
            float dy = mouse.Y - sp.Y;
            if (dx * dx + dy * dy <= hitSq)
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
        using var framePath = Theme.CreateRoundedRect(frame, Dpi.Scale(8, this));
        using var bgBrush = new SolidBrush(Theme.BgInput);
        using var borderPen = new Pen(Theme.Border, 1f);
        g.FillPath(bgBrush, framePath);
        g.DrawPath(borderPen, framePath);

        var plot = PlotRect;
        Color lineColor = ActiveLineColor;

        // Top-left title badge cleanly ABOVE plot area
        int titleX = (int)plot.Left;
        int titleY = Dpi.Scale(8, this);
        TextRenderer.DrawText(g, CurveTitle, Theme.FontSubheading, new Point(titleX, titleY), Theme.TextPrimary);

        // Gridlines & DPI-scaled axis labels
        using var gridPen = new Pen(Theme.GridLine, 1f);
        for (int duty = 0; duty <= 100; duty += 20)
        {
            float y = ToScreen(FanCurve.MinTempC, duty).Y;
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            string lbl = $"{duty}%";
            var sz = TextRenderer.MeasureText(g, lbl, Theme.FontSmall);
            TextRenderer.DrawText(g, lbl, Theme.FontSmall, new Point((int)plot.Left - sz.Width - Dpi.Scale(4, this), (int)y - sz.Height / 2), Theme.TextSecondary);
        }

        for (int temp = 30; temp <= 100; temp += 10)
        {
            float x = ToScreen(temp, 0).X;
            g.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
            string lbl = $"{temp}°C";
            var sz = TextRenderer.MeasureText(g, lbl, Theme.FontSmall);
            TextRenderer.DrawText(g, lbl, Theme.FontSmall, new Point((int)x - sz.Width / 2, (int)plot.Bottom + Dpi.Scale(6, this)), Theme.TextSecondary);
        }

        // Optional firmware floor dashed overlay
        if (_floorCurve is not null)
        {
            var floorPts = _floorCurve.Points.Select(p => ToScreen(p.TemperatureC, p.DutyPercent)).ToArray();
            using var floorPen = new Pen(Color.FromArgb(150, Theme.AccentAmber), Dpi.ScaleF(1.5f, this)) { DashStyle = DashStyle.Dash };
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
            Color.FromArgb(Theme.IsDark ? 68 : 50, lineColor),
            Color.FromArgb(4, lineColor)))
        {
            g.FillPolygon(fillBrush, poly);
        }

        using (var linePen = new Pen(lineColor, Dpi.ScaleF(2.4f, this)))
        {
            g.DrawLines(linePen, screenPts);
        }

        // Live CPU temperature crosshair
        if (_liveTempC.HasValue)
        {
            double t = Math.Clamp(_liveTempC.Value, FanCurve.MinTempC, FanCurve.MaxTempC);
            double duty = _curve.EvaluateDuty(t);
            var lp = ToScreen(t, duty);

            using var crossPen = new Pen(Color.FromArgb(175, Theme.AccentAmber), Dpi.ScaleF(1.3f, this)) { DashStyle = DashStyle.Dot };
            g.DrawLine(crossPen, lp.X, plot.Top, lp.X, plot.Bottom);

            float gR = Dpi.ScaleF(8f, this);
            float cR = Dpi.ScaleF(4f, this);
            using var glow = new SolidBrush(Color.FromArgb(80, Theme.AccentAmber));
            using var core = new SolidBrush(Theme.AccentAmber);
            g.FillEllipse(glow, lp.X - gR, lp.Y - gR, gR * 2, gR * 2);
            g.FillEllipse(core, lp.X - cR, lp.Y - cR, cR * 2, cR * 2);
        }

        // Draggable control nodes
        for (int i = 0; i < screenPts.Length; i++)
        {
            bool active = i == _dragIndex || i == _hoverIndex;
            float r = Dpi.ScaleF(active ? 6.5f : 5f, this);
            var sp = screenPts[i];

            if (active)
            {
                float hR = Dpi.ScaleF(11f, this);
                using var halo = new SolidBrush(Color.FromArgb(75, lineColor));
                g.FillEllipse(halo, sp.X - hR, sp.Y - hR, hR * 2, hR * 2);
            }

            using var dotBg = new SolidBrush(Theme.BgCard);
            using var dotPen = new Pen(active ? Theme.TextPrimary : lineColor, Dpi.ScaleF(2.2f, this));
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
            var sz = TextRenderer.MeasureText(g, tip, Theme.FontSmall);
            int padX = Dpi.Scale(6, this);
            int padY = Dpi.Scale(3, this);
            int tx = (int)Math.Clamp(sp.X - sz.Width / 2f, plot.Left + 4, plot.Right - sz.Width - padX * 2);
            int ty = (int)Math.Max(plot.Top + 4, sp.Y - sz.Height - Dpi.Scale(18, this));
            var tipRect = new Rectangle(tx - padX, ty - padY, sz.Width + padX * 2, sz.Height + padY * 2);
            using var tipPath = Theme.CreateRoundedRect(tipRect, Dpi.Scale(5, this));
            using var tipBg = new SolidBrush(Theme.TooltipBg);
            using var tipBorder = new Pen(lineColor, 1.2f);
            g.FillPath(tipBg, tipPath);
            g.DrawPath(tipBorder, tipPath);
            TextRenderer.DrawText(g, tip, Theme.FontSmall, new Point(tx, ty), Theme.TextPrimary);
        }
    }
}
