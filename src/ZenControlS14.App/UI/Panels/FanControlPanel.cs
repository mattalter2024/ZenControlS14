using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

public sealed class FanControlPanel : UserControl
{
    private readonly Label _modeContextLabel;
    private readonly Label _firmwareStatusLabel;
    private readonly CheckBox _chkApplyCustomCurves;
    private readonly CheckBox _chkLinkDualFans;
    private readonly ZenButton _btnFan1Tab;
    private readonly ZenButton _btnFan2Tab;
    private readonly FanCurveCanvas _canvas;

    // 2026 Fan Hysteresis (0x00110034)
    private readonly CheckBox _chkApplyHysteresis;
    private readonly SliderRow _hystUpSlider;
    private readonly SliderRow _hystDownSlider;
    private readonly Label _hystSupportLabel;

    // Smart Software Thermal-Mode Fallback
    private readonly CheckBox _chkSmartFallback;
    private readonly SliderRow _stdTempSlider;
    private readonly SliderRow _perfTempSlider;
    private readonly SliderRow _fullTempSlider;
    private readonly SliderRow _fallbackHystSlider;

    private FanChannel _selectedFan = FanChannel.PrimaryCpu;
    private FanProfileSettings _editingProfile = new();
    private SmartModeFallbackConfig _editingFallback = new();
    private bool _suppressEvents;

    public event EventHandler<FanProfileSettings>? FanProfileApplyRequested;
    public event EventHandler<FanChannel>? ReadStockCurveRequested;
    public event EventHandler<SmartModeFallbackConfig>? SmartFallbackChanged;

    public FanControlPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.BgWindow;
        Padding = new Padding(20, 14, 20, 16);
        AutoScroll = true;

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            BackColor = Theme.BgWindow
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // Header card
        var curveCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 415,
            Margin = new Padding(0, 0, 0, 14)
        };

        _modeContextLabel = new Label
        {
            Text = "Dual-Fan 8-Point Curves — Standard Profile",
            Font = Theme.FontHeading,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 12)
        };

        _firmwareStatusLabel = new Label
        {
            Text = "Probing ASUS EC endpoints 0x00110024 / 0x00110025...",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 36)
        };

        _chkApplyCustomCurves = new CheckBox
        {
            Text = "Apply custom 8-point curves to firmware for this mode",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 60)
        };
        _chkApplyCustomCurves.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _editingProfile.ApplyCustomCurves = _chkApplyCustomCurves.Checked;
        };

        _chkLinkDualFans = new CheckBox
        {
            Text = "Link Fan 1 & Fan 2 curves",
            Font = Theme.FontBody,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Checked = true,
            Location = new Point(380, 60)
        };
        _chkLinkDualFans.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _editingProfile.LinkDualFans = _chkLinkDualFans.Checked;
            if (_editingProfile.LinkDualFans)
                _editingProfile.SecondaryFanCurve = _editingProfile.PrimaryFanCurve.Clone();
            RefreshCanvas();
        };

        // Fan selector + preset row
        var toolbar = new FlowLayoutPanel
        {
            Location = new Point(12, 88),
            Height = 36,
            Width = 760,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = Theme.BgCard,
            WrapContents = false
        };

        _btnFan1Tab = new ZenButton("Fan 1 (CPU)", primary: true, Theme.AccentCyan) { Width = 105, Height = 30 };
        _btnFan2Tab = new ZenButton("Fan 2 (Aux)", primary: false, Theme.AccentViolet) { Width = 105, Height = 30 };
        _btnFan1Tab.Click += (_, _) => SelectFanTab(FanChannel.PrimaryCpu);
        _btnFan2Tab.Click += (_, _) => SelectFanTab(FanChannel.SecondaryAux);

        var btnStock = new ZenButton("Read BIOS") { Width = 90, Height = 30 };
        var btnWhisper = new ZenButton("Whisper") { Width = 76, Height = 30 };
        var btnBalanced = new ZenButton("Balanced") { Width = 80, Height = 30 };
        var btnCool = new ZenButton("Cool") { Width = 62, Height = 30 };
        var btnMax = new ZenButton("Max") { Width = 58, Height = 30 };
        var btnApply = new ZenButton("Apply Curves", primary: true, Theme.AccentEmerald) { Width = 112, Height = 30 };

        btnStock.Click += (_, _) => ReadStockCurveRequested?.Invoke(this, _selectedFan);
        btnWhisper.Click += (_, _) => ApplyPresetCurve(FanCurve.CreateWhisperDefault());
        btnBalanced.Click += (_, _) => ApplyPresetCurve(FanCurve.CreateBalancedDefault());
        btnCool.Click += (_, _) => ApplyPresetCurve(FanCurve.CreateCoolDefault());
        btnMax.Click += (_, _) => ApplyPresetCurve(FanCurve.CreateMaxAirflowDefault());
        btnApply.Click += (_, _) =>
        {
            _editingProfile.ApplyCustomCurves = _chkApplyCustomCurves.Checked;
            _editingProfile.LinkDualFans = _chkLinkDualFans.Checked;
            _editingProfile.ApplyHysteresis = _chkApplyHysteresis?.Checked ?? false;
            _editingProfile.HysteresisUp = _hystUpSlider?.Value ?? 3;
            _editingProfile.HysteresisDown = _hystDownSlider?.Value ?? 6;
            FanProfileApplyRequested?.Invoke(this, _editingProfile);
        };

        toolbar.Controls.AddRange([_btnFan1Tab, _btnFan2Tab, btnStock, btnWhisper, btnBalanced, btnCool, btnMax, btnApply]);

        _canvas = new FanCurveCanvas
        {
            Location = new Point(14, 130),
            Size = new Size(760, 268),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom
        };
        _canvas.CurveChanged += (_, updated) =>
        {
            if (_selectedFan == FanChannel.PrimaryCpu)
            {
                _editingProfile.PrimaryFanCurve = updated;
                if (_editingProfile.LinkDualFans)
                    _editingProfile.SecondaryFanCurve = updated.Clone();
            }
            else
            {
                _editingProfile.SecondaryFanCurve = updated;
                if (_editingProfile.LinkDualFans)
                    _editingProfile.PrimaryFanCurve = updated.Clone();
            }
        };

        curveCard.Controls.AddRange([_modeContextLabel, _firmwareStatusLabel, _chkApplyCustomCurves, _chkLinkDualFans, toolbar, _canvas]);
        stack.Controls.Add(curveCard, 0, 0);

        // Bottom 2-column grid: 2026 Hysteresis (left) + Smart Mode Auto-Curving Fallback (right)
        var bottomGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 265,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.BgWindow
        };
        bottomGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));
        bottomGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));

        // Left: 2026 Fan Hysteresis (0x00110034)
        var hystCard = new RoundedCardPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 6, 0)
        };
        var hystTitle = new Label
        {
            Text = "2026 Firmware Fan Hysteresis (0x00110034)",
            Font = Theme.FontSubheading,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 12)
        };
        _hystSupportLabel = new Label
        {
            Text = "Reduces sudden fan ramp-up on short Panther Lake boost spikes.",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Size = new Size(330, 32),
            Location = new Point(14, 34)
        };
        _chkApplyHysteresis = new CheckBox
        {
            Text = "Send custom hysteresis lag on profile apply",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 68)
        };

        var hystSlidersHost = new Panel
        {
            Location = new Point(14, 98),
            Size = new Size(320, 108),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = Theme.BgCard
        };
        _hystUpSlider = new SliderRow("Spin-Up Delay (ramp dampening)", 0, 10, 3, v => $"{v} s", 1);
        _hystDownSlider = new SliderRow("Spin-Down Delay (cool-down tail)", 0, 10, 6, v => $"{v} s", 1);
        hystSlidersHost.Controls.Add(_hystDownSlider);
        hystSlidersHost.Controls.Add(_hystUpSlider);

        hystCard.Controls.AddRange([hystTitle, _hystSupportLabel, _chkApplyHysteresis, hystSlidersHost]);
        bottomGrid.Controls.Add(hystCard, 0, 0);

        // Right: Smart Thermal-Mode Auto-Curving Fallback
        var fallbackCard = new RoundedCardPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(6, 0, 0, 0)
        };
        var fbTitle = new Label
        {
            Text = "Smart Thermal-Mode Auto-Governor (Fallback)",
            Font = Theme.FontSubheading,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 12)
        };
        var fbDesc = new Label
        {
            Text = "Works on ALL Zenbook BIOS versions: auto-shifts Whisper / Standard / Performance / Full-Speed by CPU temp.",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Size = new Size(390, 30),
            Location = new Point(14, 34)
        };
        _chkSmartFallback = new CheckBox
        {
            Text = "Enable automatic thermal mode steering",
            Font = Theme.FontBody,
            ForeColor = Theme.AccentEmerald,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 66)
        };

        var fbSliders = new Panel
        {
            Location = new Point(14, 92),
            Size = new Size(390, 160),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = Theme.BgCard
        };
        _stdTempSlider = new SliderRow("Whisper → Standard threshold", 45, 75, 58, v => $"{v} °C", 5);
        _perfTempSlider = new SliderRow("Standard → Performance threshold", 60, 88, 74, v => $"{v} °C", 5);
        _fullTempSlider = new SliderRow("Performance → Full-Speed threshold", 75, 96, 86, v => $"{v} °C", 5);
        _fallbackHystSlider = new SliderRow("Step-down hysteresis margin", 3, 15, 6, v => $"-{v} °C", 2);

        // Dock=Top adds in reverse order visually
        fbSliders.Controls.Add(_fallbackHystSlider);
        fbSliders.Controls.Add(_fullTempSlider);
        fbSliders.Controls.Add(_perfTempSlider);
        fbSliders.Controls.Add(_stdTempSlider);

        EventHandler emitFallback = (_, _) =>
        {
            if (_suppressEvents) return;
            _editingFallback.Enabled = _chkSmartFallback.Checked;
            _editingFallback.StandardEntryTempC = _stdTempSlider.Value;
            _editingFallback.PerformanceEntryTempC = Math.Max(_stdTempSlider.Value + 5, _perfTempSlider.Value);
            _editingFallback.FullSpeedEntryTempC = Math.Max(_editingFallback.PerformanceEntryTempC + 5, _fullTempSlider.Value);
            _editingFallback.HysteresisDeltaC = _fallbackHystSlider.Value;
            SmartFallbackChanged?.Invoke(this, _editingFallback);
        };

        _chkSmartFallback.CheckedChanged += emitFallback;
        _stdTempSlider.ValueChanged += emitFallback;
        _perfTempSlider.ValueChanged += emitFallback;
        _fullTempSlider.ValueChanged += emitFallback;
        _fallbackHystSlider.ValueChanged += emitFallback;

        fallbackCard.Controls.AddRange([fbTitle, fbDesc, _chkSmartFallback, fbSliders]);
        bottomGrid.Controls.Add(fallbackCard, 1, 0);

        stack.Controls.Add(bottomGrid, 0, 1);
        Controls.Add(stack);
    }

    public void LoadState(ThermalMode activeMode, FanProfileSettings profile, SmartModeFallbackConfig fallback, HardwareCapabilities caps, FanCurve? floorCurve)
    {
        _suppressEvents = true;
        try
        {
            _editingProfile = profile;
            _editingFallback = fallback;

            _modeContextLabel.Text = $"Dual-Fan 8-Point Curves — {Ux5406AaHardwareSpecs.Modes[activeMode].Name} Profile";
            _firmwareStatusLabel.Text = caps.SupportsCustomCpuFanCurve
                ? "Direct EC 8-point fan curve endpoints (0x00110024 / 0x00110025) detected — drag nodes to tune."
                : "BIOS did not expose readback on 0x00110024. You can still test Apply Curves or use the Smart Auto-Governor below.";

            _chkApplyCustomCurves.Checked = profile.ApplyCustomCurves;
            _chkLinkDualFans.Checked = profile.LinkDualFans;

            _chkApplyHysteresis.Checked = profile.ApplyHysteresis;
            _chkApplyHysteresis.Enabled = caps.SupportsFanHysteresis;
            _hystUpSlider.Value = profile.HysteresisUp;
            _hystDownSlider.Value = profile.HysteresisDown;
            _hystUpSlider.SliderEnabled = caps.SupportsFanHysteresis;
            _hystDownSlider.SliderEnabled = caps.SupportsFanHysteresis;
            _hystSupportLabel.Text = caps.SupportsFanHysteresis
                ? "2026 fan hysteresis endpoint (0x00110034) supported by your BIOS."
                : "Endpoint 0x00110034 not reported by this BIOS revision.";

            _chkSmartFallback.Checked = fallback.Enabled;
            _stdTempSlider.Value = fallback.StandardEntryTempC;
            _perfTempSlider.Value = fallback.PerformanceEntryTempC;
            _fullTempSlider.Value = fallback.FullSpeedEntryTempC;
            _fallbackHystSlider.Value = fallback.HysteresisDeltaC;

            _canvas.FirmwareFloor = floorCurve;
            RefreshCanvas();
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    public void SetLoadedStockCurve(FanChannel channel, FanCurve curve)
    {
        if (channel == FanChannel.PrimaryCpu)
            _editingProfile.PrimaryFanCurve = curve.Clone();
        else
            _editingProfile.SecondaryFanCurve = curve.Clone();

        if (_editingProfile.LinkDualFans)
        {
            _editingProfile.PrimaryFanCurve = curve.Clone();
            _editingProfile.SecondaryFanCurve = curve.Clone();
        }
        RefreshCanvas();
    }

    public void UpdateLiveTemperature(double? cpuTempC)
    {
        _canvas.LiveTemperatureC = cpuTempC;
    }

    private void SelectFanTab(FanChannel channel)
    {
        _selectedFan = channel;
        bool isCpu = channel == FanChannel.PrimaryCpu;
        _btnFan1Tab.BackColor = isCpu ? Color.FromArgb(24, 65, 90) : Theme.BgCardHover;
        _btnFan1Tab.FlatAppearance.BorderColor = isCpu ? Theme.AccentCyan : Theme.Border;
        _btnFan2Tab.BackColor = !isCpu ? Color.FromArgb(52, 40, 88) : Theme.BgCardHover;
        _btnFan2Tab.FlatAppearance.BorderColor = !isCpu ? Theme.AccentViolet : Theme.Border;
        RefreshCanvas();
    }

    private void ApplyPresetCurve(FanCurve preset)
    {
        if (_selectedFan == FanChannel.PrimaryCpu || _editingProfile.LinkDualFans)
            _editingProfile.PrimaryFanCurve = preset.Clone();
        if (_selectedFan == FanChannel.SecondaryAux || _editingProfile.LinkDualFans)
            _editingProfile.SecondaryFanCurve = preset.Clone();
        RefreshCanvas();
    }

    private void RefreshCanvas()
    {
        bool isCpu = _selectedFan == FanChannel.PrimaryCpu;
        _canvas.LineColor = isCpu ? Theme.AccentCyan : Theme.AccentViolet;
        _canvas.CurveTitle = isCpu ? "Fan 1 (CPU Vapor-Chamber Primary)" : "Fan 2 (Secondary Aux Fan)";
        _canvas.Curve = isCpu ? _editingProfile.PrimaryFanCurve : _editingProfile.SecondaryFanCurve;
    }
}
