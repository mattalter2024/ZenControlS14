using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

/// <summary>
/// Dedicated CPU &amp; Boost tab: Windows Power Mode overlays, Turbo Boost, Intel HWP EPP,
/// Processor State %, and Max CPU Frequency MHz cap — all using DPI-safe auto-sizing rows.
/// </summary>
public sealed class CpuControlPanel : UserControl
{
    private readonly Label _headerLabel;
    private readonly ComboBox _cmbPowerOverlay;
    private readonly CheckBox _chkBoostOverride;
    private readonly ComboBox _cmbBoostMode;
    private readonly CheckBox _chkEppOverride;
    private readonly SliderRow _eppSlider;
    private readonly CheckBox _chkStateOverride;
    private readonly SliderRow _minStateSlider;
    private readonly SliderRow _maxStateSlider;
    private readonly CheckBox _chkFreqOverride;
    private readonly SliderRow _maxFreqSlider;

    private ThermalMode _activeMode = ThermalMode.Standard;
    private CpuSettings _editing = new();
    private bool _suppress;

    public event EventHandler<CpuSettings>? CpuSettingsApplyRequested;

    private static readonly (string Label, string Guid)[] OverlayOptions =
    [
        ("Best Power Efficiency (Quiet / Max Battery)", Ux5406AaHardwareSpecs.WinPowerModeEfficiency),
        ("Balanced (Windows Default)", Ux5406AaHardwareSpecs.WinPowerModeBalanced),
        ("Best Performance (Max Responsiveness)", Ux5406AaHardwareSpecs.WinPowerModePerformance)
    ];

    private static readonly (string Label, CpuBoostMode Mode)[] BoostOptions =
    [
        ("Disabled (Coolest & Quietest — Base Clock Only)", CpuBoostMode.Disabled),
        ("Enabled", CpuBoostMode.Enabled),
        ("Aggressive (Stock Full Turbo)", CpuBoostMode.Aggressive),
        ("Efficient Enabled", CpuBoostMode.EfficientEnabled),
        ("Efficient Aggressive (Recommended for Panther Lake)", CpuBoostMode.EfficientAggressive),
        ("Aggressive At Guaranteed", CpuBoostMode.AggressiveAtGuaranteed),
        ("Efficient Aggressive At Guaranteed", CpuBoostMode.EfficientAggressiveAtGuaranteed)
    ];

    public CpuControlPanel()
    {
        UiFactory.ConfigureDpiTab(this);
        Padding = new Padding(20, 14, 20, 16);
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

        // Card 1: Power Overlay & Turbo Boost
        var schedCard = new RoundedCardPanel();
        var schedStack = UiFactory.CreateCardStack(schedCard);

        _headerLabel = UiFactory.Heading("Windows 11 CPU Scheduling & Turbo Boost — Standard Profile");
        schedStack.Controls.Add(_headerLabel, 0, 0);
        schedStack.Controls.Add(UiFactory.Description("Applied via native Windows 11 Power APIs (zero unsigned kernel drivers required)."), 0, 1);

        var formGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 4, 0, 4)
        };
        formGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        formGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var lblOverlay = new Label
        {
            Text = "Windows Power Mode Overlay:",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            Tag = ThemeRole.TextPrimary,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 16, 10)
        };
        _cmbPowerOverlay = UiFactory.DarkCombo(340);
        _cmbPowerOverlay.Dock = DockStyle.Fill;
        foreach (var opt in OverlayOptions) _cmbPowerOverlay.Items.Add(opt.Label);
        _cmbPowerOverlay.SelectedIndex = 1;

        _chkBoostOverride = UiFactory.DarkCheckBox("Override CPU Turbo Boost Policy:");
        _chkBoostOverride.Anchor = AnchorStyles.Left;
        _chkBoostOverride.Margin = new Padding(0, 6, 16, 6);

        _cmbBoostMode = UiFactory.DarkCombo(340);
        _cmbBoostMode.Dock = DockStyle.Fill;
        foreach (var opt in BoostOptions) _cmbBoostMode.Items.Add(opt.Label);
        _cmbBoostMode.SelectedIndex = 4;
        _chkBoostOverride.CheckedChanged += (_, _) => _cmbBoostMode.Enabled = _chkBoostOverride.Checked;

        formGrid.Controls.Add(lblOverlay, 0, 0);
        formGrid.Controls.Add(_cmbPowerOverlay, 1, 0);
        formGrid.Controls.Add(_chkBoostOverride, 0, 1);
        formGrid.Controls.Add(_cmbBoostMode, 1, 1);
        schedStack.Controls.Add(formGrid, 0, 2);

        root.Controls.Add(schedCard, 0, 0);

        // Card 2: Intel HWP EPP, Processor State % & Max Frequency Cap
        var clockCard = new RoundedCardPanel();
        var clockStack = UiFactory.CreateCardStack(clockCard);

        clockStack.Controls.Add(UiFactory.Heading("Intel HWP Efficiency, State & Clock Ceiling"), 0, 0);

        _chkEppOverride = UiFactory.DarkCheckBox("Override Intel HWP Energy Performance Preference (0 = Max Perf, 100 = Quiet / Battery)");
        _eppSlider = new SliderRow("Intel HWP EPP Target", 0, 100, 50, v => $"{v} ({(v <= 25 ? "Performance" : v >= 75 ? "Efficiency" : "Balanced")})", 10);
        _chkEppOverride.CheckedChanged += (_, _) => _eppSlider.SliderEnabled = _chkEppOverride.Checked;

        _chkStateOverride = UiFactory.DarkCheckBox("Limit Processor Power State % (softly caps clock headroom)");
        var stateRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.BgCard,
            Margin = new Padding(0)
        };
        stateRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        stateRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        _minStateSlider = new SliderRow("Minimum Processor State", 0, 100, 5, v => $"{v}%", 5) { Margin = new Padding(0, 4, 10, 8) };
        _maxStateSlider = new SliderRow("Maximum Processor State", 25, 100, 100, v => $"{v}%", 5) { Margin = new Padding(10, 4, 0, 8) };
        stateRow.Controls.Add(_minStateSlider, 0, 0);
        stateRow.Controls.Add(_maxStateSlider, 1, 0);

        _chkStateOverride.CheckedChanged += (_, _) =>
        {
            _minStateSlider.SliderEnabled = _chkStateOverride.Checked;
            _maxStateSlider.SliderEnabled = _chkStateOverride.Checked;
        };

        _chkFreqOverride = UiFactory.DarkCheckBox("Cap Maximum CPU Frequency (MHz) — great for silencing Panther Lake boost spikes");
        _maxFreqSlider = new SliderRow("Maximum Frequency Cap", 0, 4900, 0, v => v == 0 ? "Unlimited" : $"{v} MHz ({v / 1000.0:F2} GHz)", 200);
        _chkFreqOverride.CheckedChanged += (_, _) => _maxFreqSlider.SliderEnabled = _chkFreqOverride.Checked;

        var actionFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 8, 0, 0)
        };
        var btnApply = new ZenButton("Apply CPU Settings", primary: true, () => Theme.AccentCyan) { Margin = new Padding(0, 0, 8, 0) };
        var btnReset = new ZenButton("Reset Mode Defaults");
        btnApply.Click += (_, _) => EmitApply();
        btnReset.Click += (_, _) =>
        {
            var reset = CpuSettings.CreateDefaultFor(_activeMode);
            // Preserve ACPI PL1/PL2 settings owned by Power Limits tab
            reset.ApplyAcpiPowerLimits = _editing.ApplyAcpiPowerLimits;
            reset.Pl1SustainedWatts = _editing.Pl1SustainedWatts;
            reset.Pl2ShortBurstWatts = _editing.Pl2ShortBurstWatts;
            _editing = reset;
            LoadValuesToControls();
        };
        actionFlow.Controls.Add(btnApply);
        actionFlow.Controls.Add(btnReset);

        clockStack.Controls.Add(_chkEppOverride, 0, 1);
        clockStack.Controls.Add(_eppSlider, 0, 2);
        clockStack.Controls.Add(_chkStateOverride, 0, 3);
        clockStack.Controls.Add(stateRow, 0, 4);
        clockStack.Controls.Add(_chkFreqOverride, 0, 5);
        clockStack.Controls.Add(_maxFreqSlider, 0, 6);
        clockStack.Controls.Add(actionFlow, 0, 7);

        root.Controls.Add(clockCard, 0, 1);
        Controls.Add(root);
    }

    public void LoadState(ThermalMode activeMode, CpuSettings settings)
    {
        _suppress = true;
        try
        {
            _activeMode = activeMode;
            _editing = settings.Clone();
            _headerLabel.Text = $"Windows 11 CPU Scheduling & Turbo Boost — {Ux5406AaHardwareSpecs.Modes[activeMode].Name} Profile";
            LoadValuesToControls();
        }
        finally
        {
            _suppress = false;
        }
    }

    private void LoadValuesToControls()
    {
        int ovIdx = Array.FindIndex(OverlayOptions, o => o.Guid.Equals(_editing.WindowsPowerModeGuid, StringComparison.OrdinalIgnoreCase));
        _cmbPowerOverlay.SelectedIndex = ovIdx >= 0 ? ovIdx : 1;

        _chkBoostOverride.Checked = _editing.OverrideCpuBoost;
        int bIdx = Array.FindIndex(BoostOptions, b => b.Mode == _editing.CpuBoost);
        _cmbBoostMode.SelectedIndex = bIdx >= 0 ? bIdx : 4;
        _cmbBoostMode.Enabled = _editing.OverrideCpuBoost;

        _chkEppOverride.Checked = _editing.OverrideEpp;
        _eppSlider.Value = _editing.EnergyPerformancePreference;
        _eppSlider.SliderEnabled = _editing.OverrideEpp;

        _chkStateOverride.Checked = _editing.OverrideProcessorState;
        _minStateSlider.Value = _editing.MinProcessorStatePercent;
        _maxStateSlider.Value = _editing.MaxProcessorStatePercent;
        _minStateSlider.SliderEnabled = _editing.OverrideProcessorState;
        _maxStateSlider.SliderEnabled = _editing.OverrideProcessorState;

        _chkFreqOverride.Checked = _editing.OverrideMaxFrequency;
        _maxFreqSlider.Value = _editing.MaxFrequencyMhz;
        _maxFreqSlider.SliderEnabled = _editing.OverrideMaxFrequency;
    }

    private void EmitApply()
    {
        if (_suppress) return;
        _editing.WindowsPowerModeGuid = OverlayOptions[Math.Clamp(_cmbPowerOverlay.SelectedIndex, 0, OverlayOptions.Length - 1)].Guid;
        _editing.OverrideCpuBoost = _chkBoostOverride.Checked;
        _editing.CpuBoost = BoostOptions[Math.Clamp(_cmbBoostMode.SelectedIndex, 0, BoostOptions.Length - 1)].Mode;
        _editing.OverrideEpp = _chkEppOverride.Checked;
        _editing.EnergyPerformancePreference = _eppSlider.Value;
        _editing.OverrideProcessorState = _chkStateOverride.Checked;
        _editing.MinProcessorStatePercent = _minStateSlider.Value;
        _editing.MaxProcessorStatePercent = Math.Max(_minStateSlider.Value, _maxStateSlider.Value);
        _editing.OverrideMaxFrequency = _chkFreqOverride.Checked;
        _editing.MaxFrequencyMhz = _maxFreqSlider.Value;

        CpuSettingsApplyRequested?.Invoke(this, _editing.Clone());
    }
}
