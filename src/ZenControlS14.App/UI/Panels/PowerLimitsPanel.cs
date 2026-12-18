using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

/// <summary>
/// Dedicated Power Limits tab for ASUS Firmware CPU wattage controls (SPL / PL1 &amp; sPPT / PL2).
/// </summary>
public sealed class PowerLimitsPanel : UserControl
{
    private readonly Label _titleLabel;
    private readonly Label _statusLabel;
    private readonly CheckBox _chkApplyAcpiLimits;
    private readonly SliderRow _pl1Slider;
    private readonly SliderRow _pl2Slider;
    private readonly ZenButton _btnApply;
    private readonly FlowLayoutPanel _presetsFlow;

    private CpuSettings _editing = new();
    private bool _suppress;

    public event EventHandler<CpuSettings>? PowerLimitsApplyRequested;

    public PowerLimitsPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.BgWindow;
        Padding = new Padding(22, 16, 22, 18);
        AutoScroll = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Theme.BgWindow
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // Main Power Limits Card
        var card = new RoundedCardPanel();
        var stack = UiFactory.CreateCardStack(card);

        _titleLabel = UiFactory.Heading("ASUS Firmware CPU Wattage Limits — Standard Profile");
        _statusLabel = UiFactory.Description("Probing ASUS ACPI endpoints 0x001200A3 (SPL / PL1) and 0x001200A0 (sPPT / PL2)...");
        _chkApplyAcpiLimits = UiFactory.DarkCheckBox("Override ASUS ACPI PL1 / PL2 wattage limits on this profile", ThemeRole.AccentAmber);

        _presetsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 4, 0, 10)
        };

        AddPreset("Ultra Quiet (12W / 24W)", 12, 24);
        AddPreset("Standard (17W / 40W)", 17, 40);
        AddPreset("UX5406AA Stock (28W / 57W)", 28, 57);
        AddPreset("Max Safe (32W / 60W)", 32, 60);

        _pl1Slider = new SliderRow(
            "SPL / PL1 — Sustained CPU Power Limit",
            Ux5406AaHardwareSpecs.SafeMinPl1Watts,
            Ux5406AaHardwareSpecs.SafeMaxPl1Watts,
            28,
            v => $"{v} W",
            2);

        _pl2Slider = new SliderRow(
            "sPPT / PL2 — Short-Burst CPU Power Limit",
            Ux5406AaHardwareSpecs.SafeMinPl2Watts,
            Ux5406AaHardwareSpecs.SafeMaxPl2Watts,
            57,
            v => $"{v} W",
            5);

        _pl1Slider.ValueChanged += (_, _) =>
        {
            if (_pl2Slider.Value < _pl1Slider.Value)
                _pl2Slider.Value = _pl1Slider.Value;
        };

        _chkApplyAcpiLimits.CheckedChanged += (_, _) => UpdateEnabledState();

        _btnApply = new ZenButton("Apply Power Limits", primary: true, () => Theme.AccentAmber)
        {
            Margin = new Padding(0, 8, 0, 0)
        };
        _btnApply.Click += (_, _) => EmitApply();

        stack.Controls.Add(_titleLabel, 0, 0);
        stack.Controls.Add(_statusLabel, 0, 1);
        stack.Controls.Add(_chkApplyAcpiLimits, 0, 2);
        stack.Controls.Add(_presetsFlow, 0, 3);
        stack.Controls.Add(_pl1Slider, 0, 4);
        stack.Controls.Add(_pl2Slider, 0, 5);
        stack.Controls.Add(_btnApply, 0, 6);

        root.Controls.Add(card, 0, 0);

        // UX5406AA Hardware Reference Card
        var infoCard = new RoundedCardPanel();
        var infoStack = UiFactory.CreateCardStack(infoCard);
        infoStack.Controls.Add(UiFactory.Heading("Zenbook S 14 (UX5406AA) Thermal Envelope Reference"), 0, 0);
        infoStack.Controls.Add(UiFactory.Description(
            "• Whisper firmware preset: ~12 W sustained TDP (<28 dBA fan noise)\n" +
            "• Standard firmware preset: ~17 W sustained TDP (~35 dBA fan noise)\n" +
            "• Performance firmware preset: 28 W sustained PL1 / 57 W short-burst PL2 (~45 dBA)\n" +
            "• Note: If your UX5406AA BIOS locks 0x001200A3/A0, use the Overview thermal presets together with the CPU & Boost tab (EPP + Max Frequency Cap) for full wattage & heat control."), 0, 1);

        root.Controls.Add(infoCard, 0, 1);
        Controls.Add(root);
    }

    private void AddPreset(string label, int pl1, int pl2)
    {
        var btn = new ZenButton(label) { Margin = new Padding(0, 0, 8, 6) };
        btn.Click += (_, _) =>
        {
            _pl1Slider.Value = pl1;
            _pl2Slider.Value = pl2;
        };
        _presetsFlow.Controls.Add(btn);
    }

    public void LoadState(ThermalMode activeMode, CpuSettings settings, HardwareCapabilities caps)
    {
        _suppress = true;
        try
        {
            _editing = settings.Clone();
            _titleLabel.Text = $"ASUS Firmware CPU Wattage Limits — {Ux5406AaHardwareSpecs.Modes[activeMode].Name} Profile";

            bool supported = caps.SupportsAcpiPl1 || caps.SupportsAcpiPl2;
            _statusLabel.Text = supported
                ? "ASUS ACPI PL1/PL2 endpoints detected! Values are safely bounded to the UX5406AA cooling envelope (8–35 W PL1, 15–65 W PL2)."
                : "Endpoints 0x001200A3 / 0x001200A0 were not exposed by this Zenbook BIOS (power limits are managed by Whisper / Standard / Performance firmware presets).";
            _statusLabel.ForeColor = supported ? Theme.AccentEmerald : Theme.AccentAmber;

            _chkApplyAcpiLimits.Enabled = supported;
            _chkApplyAcpiLimits.Checked = supported && _editing.ApplyAcpiPowerLimits;
            _pl1Slider.Value = _editing.Pl1SustainedWatts;
            _pl2Slider.Value = _editing.Pl2ShortBurstWatts;
            _btnApply.Enabled = supported;
            UpdateEnabledState();
        }
        finally
        {
            _suppress = false;
        }
    }

    private void UpdateEnabledState()
    {
        bool on = _chkApplyAcpiLimits.Enabled && _chkApplyAcpiLimits.Checked;
        _pl1Slider.SliderEnabled = on;
        _pl2Slider.SliderEnabled = on;
        _presetsFlow.Enabled = on;
    }

    private void EmitApply()
    {
        if (_suppress) return;
        _editing.ApplyAcpiPowerLimits = _chkApplyAcpiLimits.Checked;
        _editing.Pl1SustainedWatts = _pl1Slider.Value;
        _editing.Pl2ShortBurstWatts = Math.Max(_pl1Slider.Value, _pl2Slider.Value);
        PowerLimitsApplyRequested?.Invoke(this, _editing.Clone());
    }
}
