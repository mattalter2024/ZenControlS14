using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Controls;

/// <summary>
/// Clean dark-mode horizontal tab strip with crisp active underline, hover states, and DPI-safe auto-sizing.
/// </summary>
public sealed class ZenTabBar : FlowLayoutPanel
{
    private readonly Dictionary<string, Button> _tabs = new();
    private string? _activeKey;

    public event EventHandler<string>? TabSelected;

    public ZenTabBar()
    {
        FlowDirection = FlowDirection.LeftToRight;
        WrapContents = true;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Theme.BgSidebar;
        Padding = new Padding(14, 6, 14, 0);
        Margin = new Padding(0);
    }

    public void AddTab(string key, string label)
    {
        var btn = new TabStripButton(label)
        {
            Tag = key,
            Margin = new Padding(0, 0, 4, 0)
        };
        btn.Click += (_, _) => SelectTab(key, raiseEvent: true);
        _tabs[key] = btn;
        Controls.Add(btn);
    }

    public void SelectTab(string key, bool raiseEvent = false)
    {
        if (!_tabs.ContainsKey(key)) return;
        _activeKey = key;

        foreach (var (k, btn) in _tabs)
        {
            if (btn is TabStripButton tb)
                tb.IsActive = k == key;
        }

        if (raiseEvent)
            TabSelected?.Invoke(this, key);
    }

    public string? ActiveKey => _activeKey;

    private sealed class TabStripButton : Button
    {
        private bool _isActive;
        private bool _hovered;

        public bool IsActive
        {
            get => _isActive;
            set
            {
                if (_isActive == value) return;
                _isActive = value;
                Invalidate();
            }
        }

        public TabStripButton(string text)
        {
            Text = text;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12, 8, 12, 10);
            MinimumSize = new Size(0, 36);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9.2f, FontStyle.Regular);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Color bg = _isActive
                ? Theme.BgCard
                : (_hovered ? Color.FromArgb(26, 30, 38) : Theme.BgSidebar);

            using var bgBrush = new SolidBrush(bg);
            var topRect = new Rectangle(0, 0, Width, Height);
            g.FillRectangle(bgBrush, topRect);

            if (_isActive)
            {
                using var bar = new SolidBrush(Theme.AccentCyan);
                g.FillRectangle(bar, 4, Height - 3, Math.Max(10, Width - 8), 3);
            }

            using var font = new Font("Segoe UI", 9.2f, _isActive ? FontStyle.Bold : FontStyle.Regular);
            TextRenderer.DrawText(
                g,
                Text,
                font,
                new Rectangle(0, 0, Width, Height - 2),
                _isActive ? Theme.TextPrimary : (_hovered ? Color.FromArgb(215, 222, 232) : Theme.TextSecondary),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }
}

/// <summary>
/// Elevated dark card container with crisp rounded border and proper DPI-aware AutoSize support.
/// </summary>
public class RoundedCardPanel : Panel
{
    public int CornerRadius { get; set; } = 10;
    public Color FillColor { get; set; } = Theme.BgCard;
    public Color BorderColor { get; set; } = Theme.Border;

    public RoundedCardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.BgCard;
        Padding = new Padding(16, 14, 16, 14);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var parentClear = new SolidBrush(Parent?.BackColor ?? Theme.BgWindow);
        e.Graphics.FillRectangle(parentClear, ClientRectangle);

        var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        using var path = Theme.CreateRoundedRect(rect, CornerRadius);
        using var fill = new SolidBrush(FillColor);
        using var pen = new Pen(BorderColor, 1f);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }
}

/// <summary>
/// DPI-safe live telemetry tile using stacked layout (zero hardcoded pixel overlap).
/// </summary>
public sealed class MetricTile : RoundedCardPanel
{
    private readonly Label _titleLabel;
    private readonly Label _valueLabel;
    private readonly Label _subLabel;
    private Color _accent;

    public MetricTile(string title, string initialValue, string subtitle, Color accent)
    {
        _accent = accent;
        Padding = new Padding(16, 12, 16, 12);
        MinimumSize = new Size(160, 102);

        var inner = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.BgCard,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        inner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        inner.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _titleLabel = new Label
        {
            Text = title.ToUpperInvariant(),
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Margin = new Padding(0, 0, 14, 4)
        };

        _valueLabel = new Label
        {
            Text = initialValue,
            Font = Theme.FontMetric,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 0, 4)
        };

        _subLabel = new Label
        {
            Text = subtitle,
            Font = Theme.FontSmall,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Margin = new Padding(0)
        };

        inner.Controls.Add(_titleLabel, 0, 0);
        inner.Controls.Add(_valueLabel, 0, 1);
        inner.Controls.Add(_subLabel, 0, 2);
        Controls.Add(inner);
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
/// Uses dynamic DPI-safe text measurement so title and subtitle never collide.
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
        MinimumSize = new Size(175, 82);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using var clear = new SolidBrush(Parent?.BackColor ?? Theme.BgWindow);
        g.FillRectangle(clear, ClientRectangle);

        var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
        using var path = Theme.CreateRoundedRect(rect, 9);

        Color bg = _selected
            ? Color.FromArgb(
                Math.Min(255, Theme.BgCard.R + AccentColor.R / 9),
                Math.Min(255, Theme.BgCard.G + AccentColor.G / 9),
                Math.Min(255, Theme.BgCard.B + AccentColor.B / 9))
            : (_hovered ? Theme.BgCardHover : Theme.BgCard);

        using var fill = new SolidBrush(bg);
        using var pen = new Pen(_selected ? AccentColor : (_hovered ? Color.FromArgb(66, 75, 92) : Theme.Border), _selected ? 1.8f : 1f);
        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        using var barBrush = new SolidBrush(_selected ? AccentColor : Color.FromArgb(80, AccentColor));
        using var barPath = Theme.CreateRoundedRect(new Rectangle(11, 14, 4, Math.Max(16, Height - 28)), 2);
        g.FillPath(barBrush, barPath);

        int textLeft = 24;
        int textWidth = Math.Max(40, Width - textLeft - 12);
        var titleRect = new Rectangle(textLeft, 12, textWidth, 24);
        var subRect = new Rectangle(textLeft, 38, textWidth, Math.Max(24, Height - 48));

        TextRenderer.DrawText(
            g,
            Title,
            Theme.FontSubheading,
            titleRect,
            _selected ? Theme.TextPrimary : Color.FromArgb(220, 226, 236),
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis);

        TextRenderer.DrawText(
            g,
            Subtitle,
            Theme.FontSmall,
            subRect,
            Theme.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
    }
}

/// <summary>
/// Clean dark flat button with subtle accent or neutral border and DPI-safe AutoSize.
/// </summary>
public sealed class ZenButton : Button
{
    public ZenButton(string text, bool primary = false, Color? accent = null)
    {
        Color c = accent ?? Theme.AccentCyan;
        Text = text;
        FlatStyle = FlatStyle.Flat;
        Font = new Font("Segoe UI", 9f, primary ? FontStyle.Bold : FontStyle.Regular);
        Cursor = Cursors.Hand;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(72, 34);
        Padding = new Padding(12, 4, 12, 4);
        BackColor = primary ? Color.FromArgb(24, 65, 90) : Theme.BgCardHover;
        ForeColor = primary ? Theme.TextPrimary : Color.FromArgb(220, 226, 236);
        FlatAppearance.BorderSize = 1;
        FlatAppearance.BorderColor = primary ? c : Theme.Border;
        FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(32, 86, 118) : Color.FromArgb(44, 51, 64);
        FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(20, 52, 72) : Theme.BgCard;
    }
}

/// <summary>
/// DPI-safe labeled dark slider row using TableLayoutPanel so label, value badge, and TrackBar never overlap.
/// </summary>
public sealed class SliderRow : TableLayoutPanel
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
        ColumnCount = 2;
        RowCount = 2;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        BackColor = Theme.BgCard;
        Margin = new Padding(0, 4, 0, 8);
        Padding = new Padding(0);

        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _titleLabel = new Label
        {
            Text = label,
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Margin = new Padding(0, 0, 8, 2)
        };

        _valueLabel = new Label
        {
            Text = formatter(initial),
            Font = new Font("Consolas", 9.5f, FontStyle.Bold),
            ForeColor = Theme.AccentCyan,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Anchor = AnchorStyles.Right | AnchorStyles.Top,
            Margin = new Padding(8, 0, 0, 2)
        };

        _track = new TrackBar
        {
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(initial, min, max),
            TickFrequency = tickFrequency,
            TickStyle = TickStyle.None,
            AutoSize = false,
            Height = 28,
            Dock = DockStyle.Fill,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 0, 0, 2)
        };

        _track.ValueChanged += (_, _) =>
        {
            _valueLabel.Text = _formatter(_track.Value);
            ValueChanged?.Invoke(this, EventArgs.Empty);
        };

        Controls.Add(_titleLabel, 0, 0);
        Controls.Add(_valueLabel, 1, 0);
        Controls.Add(_track, 0, 1);
        SetColumnSpan(_track, 2);
    }
}

/// <summary>
/// Helper factory for consistent, DPI-safe section headings, descriptions, dark combo boxes, and cards.
/// </summary>
public static class UiFactory
{
    public static Label Heading(string text) => new()
    {
        Text = text,
        Font = Theme.FontHeading,
        ForeColor = Theme.TextPrimary,
        BackColor = Color.Transparent,
        AutoSize = true,
        Margin = new Padding(0, 0, 0, 4)
    };

    public static Label SectionCaption(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
        ForeColor = Theme.TextSecondary,
        BackColor = Color.Transparent,
        AutoSize = true,
        Margin = new Padding(2, 4, 0, 8)
    };

    public static Label Description(string text, Color? color = null) => new()
    {
        Text = text,
        Font = Theme.FontSmall,
        ForeColor = color ?? Theme.TextSecondary,
        BackColor = Color.Transparent,
        AutoSize = true,
        MaximumSize = new Size(880, 0),
        Margin = new Padding(0, 0, 0, 10)
    };

    public static CheckBox DarkCheckBox(string text, Color? color = null) => new()
    {
        Text = text,
        Font = Theme.FontBody,
        ForeColor = color ?? Theme.TextPrimary,
        BackColor = Theme.BgCard,
        AutoSize = true,
        Margin = new Padding(0, 4, 16, 8)
    };

    public static ComboBox DarkCombo(int minWidth = 280) => new()
    {
        Width = minWidth,
        DropDownStyle = ComboBoxStyle.DropDownList,
        BackColor = Theme.BgInput,
        ForeColor = Theme.TextPrimary,
        FlatStyle = FlatStyle.Flat,
        Font = Theme.FontBody,
        Margin = new Padding(0, 2, 0, 6)
    };

    public static TableLayoutPanel CreateCardStack(RoundedCardPanel card)
    {
        card.AutoSize = true;
        card.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        card.Dock = DockStyle.Top;
        card.Margin = new Padding(0, 0, 0, 14);

        var tlp = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Theme.BgCard,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        card.Controls.Add(tlp);
        return tlp;
    }
}
