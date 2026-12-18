using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;
using ZenControlS14.Core.Services;

namespace ZenControlS14.App.UI.Panels;

/// <summary>
/// Dedicated Power tab: instant Windows Power Mode &amp; Power Plan switcher plus
/// ASUS Firmware CPU wattage controls (SPL / PL1 &amp; sPPT / PL2).
/// </summary>
public sealed class PowerLimitsPanel : UserControl
{
    private readonly Dictionary<string, ZenButton> _powerModeButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly ComboBox _cmbPowerPlan;
    private readonly Label _winPowerStatusLabel;

    private readonly Label _titleLabel;
    private readonly Label _statusLabel;
    private readonly CheckBox _chkApplyAcpiLimits;
    private readonly SliderRow _pl1Slider;
    private readonly SliderRow _pl2Slider;
    private readonly ZenButton _btnApply;
    private readonly FlowLayoutPanel _presetsFlow;

    private IReadOnlyList<PowerPlanInfo> _powerPlans = [];
    private CpuSettings _editing = new();
    private bool _suppress;

    public event EventHandler<string>? WindowsPowerModeSelected;
    public event EventHandler<Guid>? WindowsPowerPlanSelected;
    public event EventHandler<CpuSettings>? PowerLimitsApplyRequested;

    public PowerLimitsPanel()
    {
        UiFactory.ConfigureDpiTab(this);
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

        // Card 1: Direct Windows Power Mode & Power Plan Controls
        var winPowerCard = new RoundedCardPanel();
        var winPowerStack = UiFactory.CreateCardStack(winPowerCard);

        winPowerStack.Controls.Add(UiFactory.Heading("Windows 11 Power Mode & Power Plan"), 0, 0);
        _winPowerStatusLabel = UiFactory.Description("Change Windows Power Mode overlays or switch the underlying Windows Power Plan immediately.");
        winPowerStack.Controls.Add(_winPowerStatusLabel, 0, 1);

        var modeBtnGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 2, 0, 14)
        };
        modeBtnGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        modeBtnGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        modeBtnGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));

        (string Label, string Guid, Func<Color> Accent)[] winModes =
        [
            ("Best Power Efficiency", Ux5406AaHardwareSpecs.WinPowerModeEfficiency, () => Theme.AccentEmerald),
            ("Balanced", Ux5406AaHardwareSpecs.WinPowerModeBalanced, () => Theme.AccentCyan),
            ("Best Performance", Ux5406AaHardwareSpecs.WinPowerModePerformance, () => Theme.AccentAmber)
        ];

        for (int i = 0; i < winModes.Length; i++)
        {
            var (label, guid, accent) = winModes[i];
            var btn = new ZenButton(label, primary: false, accent)
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(i == 0 ? 0 : 6, 0, i == winModes.Length - 1 ? 0 : 6, 0)
            };
            btn.Click += (_, _) => WindowsPowerModeSelected?.Invoke(this, guid);
            _powerModeButtons[guid] = btn;
            modeBtnGrid.Controls.Add(btn, i, 0);
        }
        winPowerStack.Controls.Add(modeBtnGrid, 0, 2);

        var planRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.BgCard
        };
        planRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        planRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var lblPlan = new Label
        {
            Text = "Windows Power Plan:",
            Font = Theme.FontBody,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Tag = ThemeRole.TextSecondary,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 16, 4)
        };
        _cmbPowerPlan = UiFactory.DarkCombo(320);
        _cmbPowerPlan.Dock = DockStyle.Left;
        _cmbPowerPlan.Margin = new Padding(0, 2, 0, 2);
        _cmbPowerPlan.SelectedIndexChanged += (_, _) =>
        {
            if (_suppress) return;
            int idx = _cmbPowerPlan.SelectedIndex;
            if (idx >= 0 && idx < _powerPlans.Count)
                WindowsPowerPlanSelected?.Invoke(this, _powerPlans[idx].Guid);
        };
        planRow.Controls.Add(lblPlan, 0, 0);
        planRow.Controls.Add(_cmbPowerPlan, 1, 0);
        winPowerStack.Controls.Add(planRow, 0, 3);

        root.Controls.Add(winPowerCard, 0, 0);

        // Card 2: ASUS Firmware PL1 / PL2 Wattage Limits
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
            Margin = new Padding(0, 4, 0, 12)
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
            1);

        _pl2Slider = new SliderRow(
            "sPPT / PL2 — Short-Burst CPU Power Limit",
            Ux5406AaHardwareSpecs.SafeMinPl2Watts,
            Ux5406AaHardwareSpecs.SafeMaxPl2Watts,
            57,
            v => $"{v} W",
            1);

        _pl1Slider.ValueChanged += (_, _) =>
        {
            if (_pl2Slider.Value < _pl1Slider.Value)
                _pl2Slider.Value = _pl1Slider.Value;
        };

        _chkApplyAcpiLimits.CheckedChanged += (_, _) => UpdateEnabledState();

        _btnApply = new ZenButton("Apply Power Limits", primary: true, () => Theme.AccentAmber)
        {
            Margin = new Padding(0, 10, 0, 0)
        };
        _btnApply.Click += (_, _) => EmitApply();

        stack.Controls.Add(_titleLabel, 0, 0);
        stack.Controls.Add(_statusLabel, 0, 1);
        stack.Controls.Add(_chkApplyAcpiLimits, 0, 2);
        stack.Controls.Add(_presetsFlow, 0, 3);
        stack.Controls.Add(_pl1Slider, 0, 4);
        stack.Controls.Add(_pl2Slider, 0, 5);
        stack.Controls.Add(_btnApply, 0, 6);

        root.Controls.Add(card, 0, 1);

        // Card 3: UX5406AA Hardware Reference Card
        var infoCard = new RoundedCardPanel();
        var infoStack = UiFactory.CreateCardStack(infoCard);
        infoStack.Controls.Add(UiFactory.Heading("Zenbook S 14 (UX5406AA) Thermal Envelope Reference"), 0, 0);
        infoStack.Controls.Add(UiFactory.Description(
            "• Whisper firmware preset: ~12 W sustained TDP (<28 dBA fan noise)\n" +
            "• Standard firmware preset: ~17 W sustained TDP (~35 dBA fan noise)\n" +
            "• Performance firmware preset: 28 W sustained PL1 / 57 W short-burst PL2 (~45 dBA)\n" +
            "• Tip: If your UX5406AA BIOS locks 0x001200A3/A0, pair the Windows Power Mode buttons above with the Overview thermal presets and CPU Frequency Cap."), 0, 1);

        root.Controls.Add(infoCard, 0, 2);
        Controls.Add(root);

        HandleCreated += (_, _) => _cmbPowerPlan.Width = Dpi.Scale(320, this);
    }

    private void AddPreset(string label, int pl1, int pl2)
    {
        var btn = new ZenButton(label) { Margin = new Padding(0, 0, 10, 8) };
        btn.Click += (_, _) =>
        {
            _pl1Slider.Value = pl1;
            _pl2Slider.Value = pl2;
        };
        _presetsFlow.Controls.Add(btn);
    }

    public void UpdateWindowsPowerState(string activeOverlayGuid, IReadOnlyList<PowerPlanInfo> plans, string activeOverlayLabel)
    {
        foreach (var (guid, btn) in _powerModeButtons)
        {
            Func<Color> accent = guid.Equals(Ux5406AaHardwareSpecs.WinPowerModeEfficiency, StringComparison.OrdinalIgnoreCase)
                ? () => Theme.AccentEmerald
                : guid.Equals(Ux5406AaHardwareSpecs.WinPowerModePerformance, StringComparison.OrdinalIgnoreCase)
                    ? () => Theme.AccentAmber
                    : () => Theme.AccentCyan;
            btn.SetHighlight(guid.Equals(activeOverlayGuid, StringComparison.OrdinalIgnoreCase), accent);
        }

        if (_cmbPowerPlan.DroppedDown)
            return;

        _suppress = true;
        try
        {
            bool plansChanged = _powerPlans.Count != plans.Count;
            if (!plansChanged)
            {
                for (int i = 0; i < plans.Count; i++)
                {
                    if (_powerPlans[i].Guid != plans[i].Guid || _powerPlans[i].Name != plans[i].Name)
                    {
                        plansChanged = true;
                        break;
                    }
                }
            }

            _powerPlans = plans;
            if (plansChanged || _cmbPowerPlan.Items.Count == 0)
            {
                _cmbPowerPlan.Items.Clear();
                for (int i = 0; i < plans.Count; i++)
                    _cmbPowerPlan.Items.Add(plans[i].Name);
            }

            int activeIdx = 0;
            for (int i = 0; i < plans.Count; i++)
                if (plans[i].IsActive) activeIdx = i;

            if (_cmbPowerPlan.Items.Count > 0 && _cmbPowerPlan.SelectedIndex != activeIdx)
                _cmbPowerPlan.SelectedIndex = activeIdx;

            string activePlanName = plans.FirstOrDefault(p => p.IsActive)?.Name ?? "Balanced";
            _winPowerStatusLabel.Text = $"Active Windows Power Mode: {activeOverlayLabel} · Active Plan: {activePlanName}.";
        }
        finally
        {
            _suppress = false;
        }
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
