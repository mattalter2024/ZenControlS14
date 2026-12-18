using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Controls;

/// <summary>
/// Semantic role tags so ThemeApplicator can re-skin every WinForms control live on Light/Dark toggle.
/// </summary>
public enum ThemeRole
{
    WindowSurface,
    SidebarSurface,
    CardSurface,
    InputSurface,
    BorderDivider,
    TextPrimary,
    TextSecondary,
    TextMuted,
    AccentCyan,
    AccentEmerald,
    AccentAmber,
    AccentCoral,
    AccentViolet
}

public interface IThemable
{
    void ApplyTheme();
}

/// <summary>
/// Recursively re-applies the active Light or Dark Theme palette across an entire control tree.
/// </summary>
public static class ThemeApplicator
{
    public static void ApplyRecursive(Control root)
    {
        if (root is IThemable themable)
            themable.ApplyTheme();
        else
            ApplyDefault(root);

        foreach (Control child in root.Controls)
            ApplyRecursive(child);

        root.Invalidate();
    }

    private static void ApplyDefault(Control c)
    {
        if (c.Tag is ThemeRole role)
        {
            switch (role)
            {
                case ThemeRole.WindowSurface: c.BackColor = Theme.BgWindow; break;
                case ThemeRole.SidebarSurface: c.BackColor = Theme.BgSidebar; break;
                case ThemeRole.CardSurface: c.BackColor = Theme.BgCard; break;
                case ThemeRole.InputSurface: c.BackColor = Theme.BgInput; break;
                case ThemeRole.BorderDivider: c.BackColor = Theme.Border; break;
                case ThemeRole.TextPrimary: c.ForeColor = Theme.TextPrimary; SyncLabelBg(c); break;
                case ThemeRole.TextSecondary: c.ForeColor = Theme.TextSecondary; SyncLabelBg(c); break;
                case ThemeRole.TextMuted: c.ForeColor = Theme.TextMuted; SyncLabelBg(c); break;
                case ThemeRole.AccentCyan: c.ForeColor = Theme.AccentCyan; SyncLabelBg(c); break;
                case ThemeRole.AccentEmerald: c.ForeColor = Theme.AccentEmerald; SyncLabelBg(c); break;
                case ThemeRole.AccentAmber: c.ForeColor = Theme.AccentAmber; SyncLabelBg(c); break;
                case ThemeRole.AccentCoral: c.ForeColor = Theme.AccentCoral; SyncLabelBg(c); break;
                case ThemeRole.AccentViolet: c.ForeColor = Theme.AccentViolet; SyncLabelBg(c); break;
            }
            return;
        }

        switch (c)
        {
            case ComboBox cb:
                cb.BackColor = Theme.BgInput;
                cb.ForeColor = Theme.TextPrimary;
                break;

            case ListView lv:
                lv.BackColor = Theme.BgInput;
                lv.ForeColor = Theme.TextPrimary;
                break;

            case TrackBar tb:
                tb.BackColor = c.Parent?.BackColor ?? Theme.BgCard;
                break;

            case CheckBox chk:
                chk.BackColor = c.Parent?.BackColor ?? Theme.BgCard;
                chk.ForeColor = Theme.TextPrimary;
                break;

            case Label lbl:
                lbl.BackColor = c.Parent?.BackColor ?? Theme.BgCard;
                lbl.ForeColor = Theme.TextPrimary;
                break;

            case TableLayoutPanel or FlowLayoutPanel or Panel:
                if (c.Parent is RoundedCardPanel || c.Parent?.BackColor == Theme.BgCard)
                    c.BackColor = Theme.BgCard;
                else if (c.Parent?.BackColor == Theme.BgSidebar)
                    c.BackColor = Theme.BgSidebar;
                else
                    c.BackColor = Theme.BgWindow;
                break;
        }
    }

    private static void SyncLabelBg(Control c)
    {
        if (c is Label or CheckBox)
            c.BackColor = c.Parent?.BackColor ?? Theme.BgCard;
    }
}

/// <summary>
/// Clean high-contrast horizontal tab strip supporting live Light &amp; Dark themes.
/// </summary>
public sealed class ZenTabBar : FlowLayoutPanel, IThemable
{
    private readonly Dictionary<string, TabStripButton> _tabs = new();
    private string? _activeKey;

    public bool UseWindowSurface { get; set; }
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
        var btn = new TabStripButton(label, this)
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
            btn.IsActive = k == key;

        if (raiseEvent)
            TabSelected?.Invoke(this, key);
    }

    public string? ActiveKey => _activeKey;

    public void ApplyTheme()
    {
        BackColor = UseWindowSurface ? Theme.BgWindow : Theme.BgSidebar;
        foreach (var btn in _tabs.Values)
            btn.Invalidate();
    }

    private sealed class TabStripButton : Button
    {
        private readonly ZenTabBar _owner;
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

        public TabStripButton(string text, ZenTabBar owner)
        {
            _owner = owner;
            Text = text;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(13, 9, 13, 11);
            MinimumSize = new Size(0, 38);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9.6f, FontStyle.Regular);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Color idleBg = _owner.UseWindowSurface ? Theme.BgWindow : Theme.BgSidebar;
            Color bg = _isActive
                ? Theme.Blend(idleBg, Theme.AccentCyan, Theme.IsDark ? 0.16f : 0.11f)
                : (_hovered ? Theme.BgCardHover : idleBg);

            using var bgBrush = new SolidBrush(bg);
            g.FillRectangle(bgBrush, ClientRectangle);

            if (_isActive)
            {
                using var bar = new SolidBrush(Theme.AccentCyan);
                g.FillRectangle(bar, 4, Height - 3, Math.Max(10, Width - 8), 3);
            }

            using var font = new Font("Segoe UI", 9.6f, _isActive ? FontStyle.Bold : FontStyle.Regular);
            TextRenderer.DrawText(
                g,
                Text,
                font,
                new Rectangle(0, 0, Width, Height - 2),
                _isActive ? Theme.AccentCyan : (_hovered ? Theme.TextPrimary : Theme.TextSecondary),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }
}

/// <summary>
/// Elevated card container with crisp rounded border and live Light/Dark theming.
/// </summary>
public class RoundedCardPanel : Panel, IThemable
{
    public int CornerRadius { get; set; } = 10;

    public RoundedCardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.BgCard;
        Padding = new Padding(16, 14, 16, 14);
    }

    public virtual void ApplyTheme()
    {
        BackColor = Theme.BgCard;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var parentClear = new SolidBrush(Parent?.BackColor ?? Theme.BgWindow);
        e.Graphics.FillRectangle(parentClear, ClientRectangle);

        var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        using var path = Theme.CreateRoundedRect(rect, CornerRadius);
        using var fill = new SolidBrush(Theme.BgCard);
        using var pen = new Pen(Theme.Border, 1f);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }
}

/// <summary>
/// DPI-safe live telemetry tile with high-contrast typography and live Light/Dark theming.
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
        MinimumSize = new Size(165, 108);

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
            Font = new Font("Segoe UI", 8.4f, FontStyle.Bold),
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Tag = ThemeRole.TextSecondary,
            AutoSize = true,
            Margin = new Padding(0, 0, 14, 4)
        };

        _valueLabel = new Label
        {
            Text = initialValue,
            Font = Theme.FontMetric,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            Tag = ThemeRole.TextPrimary,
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
            Tag = ThemeRole.TextMuted,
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
        e.Graphics.FillEllipse(dotBrush, Width - 22, 14, 9, 9);
    }
}

/// <summary>
/// Tactile mode-selection card button supporting live Light and Dark palettes.
/// </summary>
public sealed class ModeCardButton : Control, IThemable
{
    private bool _selected;
    private bool _hovered;

    public ThermalMode Mode { get; }
    public string Title { get; }
    public string Subtitle { get; }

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
        Cursor = Cursors.Hand;
        MinimumSize = new Size(180, 88);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
    }

    public void ApplyTheme() => Invalidate();

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using var clear = new SolidBrush(Parent?.BackColor ?? Theme.BgWindow);
        g.FillRectangle(clear, ClientRectangle);

        Color accent = Theme.AccentForMode(Mode);
        var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
        using var path = Theme.CreateRoundedRect(rect, 9);

        Color bg = _selected
            ? Theme.Blend(Theme.BgCard, accent, Theme.IsDark ? 0.16f : 0.10f)
            : (_hovered ? Theme.BgCardHover : Theme.BgCard);

        using var fill = new SolidBrush(bg);
        using var pen = new Pen(_selected ? accent : (_hovered ? Theme.TextMuted : Theme.Border), _selected ? 2f : 1f);
        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        using var barBrush = new SolidBrush(_selected ? accent : Color.FromArgb(120, accent));
        using var barPath = Theme.CreateRoundedRect(new Rectangle(12, 14, 5, Math.Max(16, Height - 28)), 2);
        g.FillPath(barBrush, barPath);

        int textLeft = 26;
        int textWidth = Math.Max(40, Width - textLeft - 12);
        var titleRect = new Rectangle(textLeft, 12, textWidth, 26);
        var subRect = new Rectangle(textLeft, 40, textWidth, Math.Max(26, Height - 50));

        TextRenderer.DrawText(
            g,
            Title,
            Theme.FontSubheading,
            titleRect,
            _selected ? Theme.TextPrimary : Theme.TextPrimary,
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
/// Clean flat button supporting primary/secondary/active states across both Light &amp; Dark themes.
/// </summary>
public sealed class ZenButton : Button, IThemable
{
    private bool _primary;
    private Func<Color>? _accentResolver;

    public ZenButton(string text, bool primary = false, Func<Color>? accentResolver = null)
    {
        _primary = primary;
        _accentResolver = accentResolver;
        Text = text;
        FlatStyle = FlatStyle.Flat;
        Font = new Font("Segoe UI", 9.4f, primary ? FontStyle.Bold : FontStyle.Regular);
        Cursor = Cursors.Hand;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(76, 36);
        Padding = new Padding(13, 5, 13, 5);
        FlatAppearance.BorderSize = 1;
        ApplyTheme();
    }

    public void SetHighlight(bool highlighted, Func<Color>? accentResolver = null)
    {
        _primary = highlighted;
        if (accentResolver is not null) _accentResolver = accentResolver;
        Font = new Font("Segoe UI", 9.4f, _primary ? FontStyle.Bold : FontStyle.Regular);
        ApplyTheme();
    }

    public void ApplyTheme()
    {
        Color accent = _accentResolver?.Invoke() ?? Theme.AccentCyan;
        if (_primary)
        {
            BackColor = Theme.IsDark ? Theme.Blend(Theme.BgCard, accent, 0.35f) : accent;
            ForeColor = Color.White;
            FlatAppearance.BorderColor = accent;
            FlatAppearance.MouseOverBackColor = Theme.IsDark ? Theme.Blend(Theme.BgCard, accent, 0.48f) : Theme.Blend(accent, Color.Black, 0.14f);
            FlatAppearance.MouseDownBackColor = Theme.Blend(accent, Color.Black, 0.25f);
        }
        else
        {
            BackColor = Theme.SecondaryButtonBg;
            ForeColor = Theme.TextPrimary;
            FlatAppearance.BorderColor = Theme.Border;
            FlatAppearance.MouseOverBackColor = Theme.SecondaryButtonHoverBg;
            FlatAppearance.MouseDownBackColor = Theme.BgCard;
        }
    }
}

/// <summary>
/// DPI-safe labeled slider row supporting live Light &amp; Dark themes.
/// </summary>
public sealed class SliderRow : TableLayoutPanel, IThemable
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
            ApplyTheme();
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
            Font = new Font("Consolas", 10f, FontStyle.Bold),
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

    public void ApplyTheme()
    {
        BackColor = Theme.BgCard;
        _titleLabel.BackColor = Theme.BgCard;
        _valueLabel.BackColor = Theme.BgCard;
        _track.BackColor = Theme.BgCard;
        _titleLabel.ForeColor = _track.Enabled ? Theme.TextPrimary : Theme.TextMuted;
        _valueLabel.ForeColor = _track.Enabled ? Theme.AccentCyan : Theme.TextMuted;
    }
}

/// <summary>
/// Helper factory for consistent, high-readability, DPI-safe controls with automatic ThemeRole tags.
/// </summary>
public static class UiFactory
{
    public static Label Heading(string text) => new()
    {
        Text = text,
        Font = Theme.FontHeading,
        ForeColor = Theme.TextPrimary,
        BackColor = Theme.BgCard,
        Tag = ThemeRole.TextPrimary,
        AutoSize = true,
        Margin = new Padding(0, 0, 0, 5)
    };

    public static Label SectionCaption(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
        ForeColor = Theme.TextSecondary,
        BackColor = Theme.BgWindow,
        Tag = ThemeRole.TextSecondary,
        AutoSize = true,
        Margin = new Padding(2, 4, 0, 8)
    };

    public static Label Description(string text, ThemeRole role = ThemeRole.TextSecondary) => new()
    {
        Text = text,
        Font = Theme.FontSmall,
        ForeColor = role == ThemeRole.AccentCyan ? Theme.AccentCyan : Theme.TextSecondary,
        BackColor = Theme.BgCard,
        Tag = role,
        AutoSize = true,
        MaximumSize = new Size(920, 0),
        Margin = new Padding(0, 0, 0, 10)
    };

    public static CheckBox DarkCheckBox(string text, ThemeRole role = ThemeRole.TextPrimary) => new()
    {
        Text = text,
        Font = Theme.FontBody,
        ForeColor = role == ThemeRole.AccentEmerald ? Theme.AccentEmerald :
                    role == ThemeRole.AccentAmber ? Theme.AccentAmber :
                    role == ThemeRole.TextSecondary ? Theme.TextSecondary : Theme.TextPrimary,
        BackColor = Theme.BgCard,
        Tag = role,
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
            Tag = ThemeRole.CardSurface,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        card.Controls.Add(tlp);
        return tlp;
    }
}
