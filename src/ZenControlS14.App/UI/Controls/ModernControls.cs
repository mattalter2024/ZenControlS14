using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Controls;

/// <summary>
/// Elevated dark card container with crisp rounded border.
/// </summary>
public class RoundedCardPanel : Panel
{
    public int CornerRadius { get; set; } = 10;
    public Color FillColor { get; set; } = Theme.BgCard;
    public Color BorderColor { get; set; } = Theme.Border;

    public RoundedCardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.BgWindow;
        Padding = new Padding(14);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.CreateRoundedRect(rect, CornerRadius);
        using var fill = new SolidBrush(FillColor);
        using var pen = new Pen(BorderColor, 1f);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }
}

/// <summary>
/// Live telemetry tile showing an icon dot, label, large numeric value, and detail subtext.
/// </summary>
public sealed class MetricTile : RoundedCardPanel
{
    private readonly Label _titleLabel;
    private readonly Label _valueLabel;
    private readonly Label _subLabel;
    private Color _accent = Theme.AccentCyan;

    public MetricTile(string title, string initialValue, string subtitle, Color accent)
    {
        _accent = accent;
        Padding = new Padding(14, 12, 14, 12);
        MinimumSize = new Size(165, 92);

        _titleLabel = new Label
        {
            Text = title.ToUpperInvariant(),
            Font = new Font("Segoe UI", 7.8f, FontStyle.Bold),
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 11)
        };

        _valueLabel = new Label
        {
            Text = initialValue,
            Font = Theme.FontMetric,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(12, 30)
        };

        _subLabel = new Label
        {
            Text = subtitle,
            Font = Theme.FontSmall,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 67)
        };

        Controls.Add(_titleLabel);
        Controls.Add(_valueLabel);
        Controls.Add(_subLabel);
    }

    public void UpdateMetric(string value, string subtitle, Color? accentOverride = null)
    {
        _valueLabel.Text = value;
        _subLabel.Text = subtitle;
        if (accentOverride.HasValue && accentOverride.Value != _accent)
        {
            _accent = accentOverride.Value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var dotBrush = new SolidBrush(_accent);
        e.Graphics.FillEllipse(dotBrush, Width - 22, 14, 8, 8);
    }
}

/// <summary>
/// Tactile dark mode-selection card button for Whisper / Standard / Performance / Full-Speed.
/// </summary>
public sealed class ModeCardButton : Control
{
    private bool _selected;
    private bool _hovered;

    public ThermalMode Mode { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public Color AccentColor { get; }

    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            Invalidate();
        }
    }

    public ModeCardButton(ThermalModeSpec spec)
    {
        Mode = spec.Mode;
        Title = spec.Name;
        Subtitle = spec.Subtitle;
        AccentColor = Theme.AccentForMode(spec.Mode);
        Cursor = Cursors.Hand;
        Size = new Size(195, 72);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        using var path = Theme.CreateRoundedRect(rect, 9);

        Color bg = _selected
            ? Color.FromArgb(30, AccentColor.R / 4 + 18, AccentColor.G / 4 + 22, AccentColor.B / 4 + 28)
            : (_hovered ? Theme.BgCardHover : Theme.BgCard);
        if (_selected)
            bg = Color.FromArgb(
                Math.Min(255, Theme.BgCard.R + AccentColor.R / 9),
                Math.Min(255, Theme.BgCard.G + AccentColor.G / 9),
                Math.Min(255, Theme.BgCard.B + AccentColor.B / 9));

        using var fill = new SolidBrush(bg);
        using var pen = new Pen(_selected ? AccentColor : (_hovered ? Color.FromArgb(66, 75, 92) : Theme.Border), _selected ? 1.8f : 1f);
        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        // Left status pill
        using var barBrush = new SolidBrush(_selected ? AccentColor : Color.FromArgb(75, AccentColor));
        using var barPath = Theme.CreateRoundedRect(new Rectangle(10, 16, 4, Height - 32), 2);
        g.FillPath(barBrush, barPath);

        using var titleBrush = new SolidBrush(_selected ? Theme.TextPrimary : Color.FromArgb(216, 222, 232));
        using var subBrush = new SolidBrush(Theme.TextSecondary);
        g.DrawString(Title, Theme.FontSubheading, titleBrush, new PointF(22, 13));
        g.DrawString(Subtitle, Theme.FontSmall, subBrush, new RectangleF(22, 34, Width - 32, 32));
    }
}

/// <summary>
/// Clean dark flat button with subtle accent or neutral border.
/// </summary>
public sealed class ZenButton : Button
{
    private readonly Color _accent;
    private readonly bool _primary;

    public ZenButton(string text, bool primary = false, Color? accent = null)
    {
        Text = text;
        _primary = primary;
        _accent = accent ?? Theme.AccentCyan;
        FlatStyle = FlatStyle.Flat;
        Font = new Font("Segoe UI", 8.8f, primary ? FontStyle.Bold : FontStyle.Regular);
        Cursor = Cursors.Hand;
        Height = 32;
        Padding = new Padding(10, 0, 10, 0);
        BackColor = primary ? Color.FromArgb(24, 65, 90) : Theme.BgCardHover;
        ForeColor = primary ? Theme.TextPrimary : Color.FromArgb(220, 226, 236);
        FlatAppearance.BorderSize = 1;
        FlatAppearance.BorderColor = primary ? _accent : Theme.Border;
        FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(32, 86, 118) : Color.FromArgb(44, 51, 64);
        FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(20, 52, 72) : Theme.BgCard;
    }
}

/// <summary>
/// Compact labeled dark slider row with unit value badge.
/// </summary>
public sealed class SliderRow : Panel
{
    private readonly Label _titleLabel;
    private readonly Label _valueLabel;
    private readonly TrackBar _track;
    private readonly Func<int, string> _formatter;

    public event EventHandler? ValueChanged;

    public int Value
    {
        get => _track.Value;
        set
        {
            int clamped = Math.Clamp(value, _track.Minimum, _track.Maximum);
            if (_track.Value != clamped)
                _track.Value = clamped;
            _valueLabel.Text = _formatter(_track.Value);
        }
    }

    public bool SliderEnabled
    {
        get => _track.Enabled;
        set
        {
            _track.Enabled = value;
            _titleLabel.ForeColor = value ? Theme.TextPrimary : Theme.TextMuted;
            _valueLabel.ForeColor = value ? Theme.AccentCyan : Theme.TextMuted;
        }
    }

    public SliderRow(string label, int min, int max, int initial, Func<int, string> formatter, int tickFrequency = 5)
    {
        _formatter = formatter;
        Height = 46;
        BackColor = Theme.BgCard;
        Dock = DockStyle.Top;

        _titleLabel = new Label
        {
            Text = label,
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(0, 4)
        };

        _valueLabel = new Label
        {
            Text = formatter(initial),
            Font = new Font("Consolas", 9.5f, FontStyle.Bold),
            ForeColor = Theme.AccentCyan,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };

        _track = new TrackBar
        {
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(initial, min, max),
            TickFrequency = tickFrequency,
            TickStyle = TickStyle.None,
            AutoSize = false,
            Height = 24,
            BackColor = Theme.BgCard,
            Location = new Point(0, 21),
            Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
        };

        _track.ValueChanged += (_, _) =>
        {
            _valueLabel.Text = _formatter(_track.Value);
            ValueChanged?.Invoke(this, EventArgs.Empty);
        };

        Controls.Add(_titleLabel);
        Controls.Add(_valueLabel);
        Controls.Add(_track);

        Resize += (_, _) =>
        {
            _valueLabel.Location = new Point(Math.Max(0, Width - _valueLabel.Width - 2), 4);
            _track.Width = Math.Max(60, Width);
        };
    }
}
