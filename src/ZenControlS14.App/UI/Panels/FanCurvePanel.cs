using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

/// <summary>
/// Dedicated Fan Curves tab: spacious full-tab 8-point interactive dual-fan curve editor.
/// </summary>
public sealed class FanCurvePanel : UserControl
{
    private readonly Label _modeContextLabel;
    private readonly Label _firmwareStatusLabel;
    private readonly CheckBox _chkApplyCustomCurves;
    private readonly CheckBox _chkLinkDualFans;
    private readonly ZenButton _btnFan1Tab;
    private readonly ZenButton _btnFan2Tab;
    private readonly FanCurveCanvas _canvas;

    private FanChannel _selectedFan = FanChannel.PrimaryCpu;
    private FanProfileSettings _editingProfile = new();
    private bool _suppressEvents;

    public event EventHandler<FanProfileSettings>? FanCurvesApplyRequested;
    public event EventHandler<FanChannel>? ReadStockCurveRequested;

    public FanCurvePanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.BgWindow;
        Padding = new Padding(22, 16, 22, 18);

        var card = new RoundedCardPanel { Dock = DockStyle.Fill };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Theme.BgCard
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Heading
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Firmware status
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Checkboxes
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Toolbar
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // Spacious Canvas

        _modeContextLabel = UiFactory.Heading("Dual-Fan 8-Point Curves — Standard Profile");
        _firmwareStatusLabel = UiFactory.Description("Probing ASUS EC endpoints 0x00110024 / 0x00110025...");

        // Checkboxes row
        var optFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 0, 0, 6)
        };

        _chkApplyCustomCurves = UiFactory.DarkCheckBox("Apply custom 8-point curves to firmware for this mode");
        _chkApplyCustomCurves.CheckedChanged += (_, _) =>
        {
            if (!_suppressEvents)
                _editingProfile.ApplyCustomCurves = _chkApplyCustomCurves.Checked;
        };

        _chkLinkDualFans = UiFactory.DarkCheckBox("Link Fan 1 & Fan 2 curves", Theme.TextSecondary);
        _chkLinkDualFans.Checked = true;
        _chkLinkDualFans.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _editingProfile.LinkDualFans = _chkLinkDualFans.Checked;
            if (_editingProfile.LinkDualFans)
                _editingProfile.SecondaryFanCurve = _editingProfile.PrimaryFanCurve.Clone();
            RefreshCanvas();
        };

        optFlow.Controls.Add(_chkApplyCustomCurves);
        optFlow.Controls.Add(_chkLinkDualFans);

        // Toolbar row (wraps cleanly on narrow windows)
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 0, 0, 10)
        };

        _btnFan1Tab = new ZenButton("Fan 1 (CPU)", primary: true, Theme.AccentCyan);
        _btnFan2Tab = new ZenButton("Fan 2 (Aux)", primary: false, Theme.AccentViolet);
        _btnFan1Tab.Click += (_, _) => SelectFanTab(FanChannel.PrimaryCpu);
        _btnFan2Tab.Click += (_, _) => SelectFanTab(FanChannel.SecondaryAux);

        var btnStock = new ZenButton("Read BIOS");
        var btnWhisper = new ZenButton("Whisper");
        var btnBalanced = new ZenButton("Balanced");
        var btnCool = new ZenButton("Cool");
        var btnMax = new ZenButton("Max");
        var btnApply = new ZenButton("Apply Curves", primary: true, Theme.AccentEmerald);

        btnStock.Click += (_, _) => ReadStockCurveRequested?.Invoke(this, _selectedFan);
        btnWhisper.Click += (_, _) => ApplyPresetCurve(FanCurve.CreateWhisperDefault());
        btnBalanced.Click += (_, _) => ApplyPresetCurve(FanCurve.CreateBalancedDefault());
        btnCool.Click += (_, _) => ApplyPresetCurve(FanCurve.CreateCoolDefault());
        btnMax.Click += (_, _) => ApplyPresetCurve(FanCurve.CreateMaxAirflowDefault());
        btnApply.Click += (_, _) =>
        {
            _editingProfile.ApplyCustomCurves = _chkApplyCustomCurves.Checked;
            _editingProfile.LinkDualFans = _chkLinkDualFans.Checked;
            FanCurvesApplyRequested?.Invoke(this, _editingProfile);
        };

        foreach (var b in new[] { _btnFan1Tab, _btnFan2Tab, btnStock, btnWhisper, btnBalanced, btnCool, btnMax, btnApply })
        {
            b.Margin = new Padding(0, 0, 6, 6);
            toolbar.Controls.Add(b);
        }

        _canvas = new FanCurveCanvas
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 0)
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

        layout.Controls.Add(_modeContextLabel, 0, 0);
        layout.Controls.Add(_firmwareStatusLabel, 0, 1);
        layout.Controls.Add(optFlow, 0, 2);
        layout.Controls.Add(toolbar, 0, 3);
        layout.Controls.Add(_canvas, 0, 4);

        card.Controls.Add(layout);
        Controls.Add(card);
    }

    public void LoadState(ThermalMode activeMode, FanProfileSettings profile, HardwareCapabilities caps, FanCurve? floorCurve)
    {
        _suppressEvents = true;
        try
        {
            _editingProfile = profile;
            _modeContextLabel.Text = $"Dual-Fan 8-Point Curves — {Ux5406AaHardwareSpecs.Modes[activeMode].Name} Profile";
            _firmwareStatusLabel.Text = caps.SupportsCustomCpuFanCurve
                ? "Direct EC 8-point fan curve endpoints (0x00110024 / 0x00110025) detected — drag any node to customize."
                : "BIOS did not expose readback on 0x00110024. You can still test Apply Curves or use the Smart Auto-Governor in the Fan Tuning tab.";

            _chkApplyCustomCurves.Checked = profile.ApplyCustomCurves;
            _chkLinkDualFans.Checked = profile.LinkDualFans;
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
        if (channel == FanChannel.PrimaryCpu || _editingProfile.LinkDualFans)
            _editingProfile.PrimaryFanCurve = curve.Clone();
        if (channel == FanChannel.SecondaryAux || _editingProfile.LinkDualFans)
            _editingProfile.SecondaryFanCurve = curve.Clone();
        RefreshCanvas();
    }

    public void UpdateLiveTemperature(double? cpuTempC) => _canvas.LiveTemperatureC = cpuTempC;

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
