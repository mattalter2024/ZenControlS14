using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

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

    // ASUS ACPI PL1 / PL2
    private readonly Label _acpiPowerStatusLabel;
    private readonly CheckBox _chkApplyAcpiLimits;
    private readonly SliderRow _pl1Slider;
    private readonly SliderRow _pl2Slider;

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

        // Card 1: Windows Power & Intel Panther Lake CPU Scheduling
        var winCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 408,
            Margin = new Padding(0, 0, 0, 14)
        };

        _headerLabel = new Label
        {
            Text = "CPU Power, Turbo Boost & Intel HWP — Standard Profile",
            Font = Theme.FontHeading,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 12)
        };

        var subNote = new Label
        {
            Text = "Applies cleanly via native Windows 11 Power APIs (zero unsigned kernel drivers required).",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 36)
        };

        var lblOverlay = new Label
        {
            Text = "Windows Power Mode Overlay",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 66)
        };
        _cmbPowerOverlay = CreateDarkCombo(new Point(240, 62), 340);
        foreach (var opt in OverlayOptions) _cmbPowerOverlay.Items.Add(opt.Label);
        _cmbPowerOverlay.SelectedIndex = 1;

        _chkBoostOverride = new CheckBox
        {
            Text = "Override CPU Turbo Boost Policy",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 102)
        };
        _cmbBoostMode = CreateDarkCombo(new Point(240, 98), 340);
        foreach (var opt in BoostOptions) _cmbBoostMode.Items.Add(opt.Label);
        _cmbBoostMode.SelectedIndex = 4;
        _chkBoostOverride.CheckedChanged += (_, _) => _cmbBoostMode.Enabled = _chkBoostOverride.Checked;

        _chkEppOverride = new CheckBox
        {
            Text = "Override Intel HWP Energy Performance Preference (EPP: 0 = Fast, 100 = Quiet/Battery)",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 138)
        };
        _eppSlider = new SliderRow("Intel HWP EPP Target", 0, 100, 50, v => $"{v} ({(v <= 25 ? "Performance" : v >= 75 ? "Efficiency" : "Balanced")})", 10)
        {
            Dock = DockStyle.None,
            Location = new Point(14, 162),
            Size = new Size(720, 44),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        _chkEppOverride.CheckedChanged += (_, _) => _eppSlider.SliderEnabled = _chkEppOverride.Checked;

        _chkStateOverride = new CheckBox
        {
            Text = "Limit Processor Power State % (throttles peak clocks for cooler operation)",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 214)
        };
        _minStateSlider = new SliderRow("Minimum Processor State", 0, 100, 5, v => $"{v}%", 5)
        {
            Dock = DockStyle.None,
            Location = new Point(14, 238),
            Size = new Size(345, 44)
        };
        _maxStateSlider = new SliderRow("Maximum Processor State", 25, 100, 100, v => $"{v}%", 5)
        {
            Dock = DockStyle.None,
            Location = new Point(380, 238),
            Size = new Size(354, 44),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        _chkStateOverride.CheckedChanged += (_, _) =>
        {
            _minStateSlider.SliderEnabled = _chkStateOverride.Checked;
            _maxStateSlider.SliderEnabled = _chkStateOverride.Checked;
        };

        _chkFreqOverride = new CheckBox
        {
            Text = "Cap Maximum CPU Frequency (MHz) — 0 = Unlimited, or cap Panther Lake boost spikes",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 294)
        };
        _maxFreqSlider = new SliderRow("Maximum Frequency Cap", 0, 4900, 0, v => v == 0 ? "Unlimited" : $"{v} MHz ({v / 1000.0:F2} GHz)", 200)
        {
            Dock = DockStyle.None,
            Location = new Point(14, 318),
            Size = new Size(720, 44),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        _chkFreqOverride.CheckedChanged += (_, _) => _maxFreqSlider.SliderEnabled = _chkFreqOverride.Checked;

        var btnApplyWin = new ZenButton("Apply CPU Settings", primary: true, Theme.AccentCyan)
        {
            Location = new Point(14, 366),
            Width = 165,
            Height = 32
        };
        btnApplyWin.Click += (_, _) => EmitApply();

        var btnResetDefaults = new ZenButton("Reset Mode Defaults")
        {
            Location = new Point(190, 366),
            Width = 155,
            Height = 32
        };
        btnResetDefaults.Click += (_, _) =>
        {
            _editing = CpuSettings.CreateDefaultFor(ThermalMode.Standard);
            LoadValuesToControls();
        };

        winCard.Controls.AddRange([
            _headerLabel, subNote, lblOverlay, _cmbPowerOverlay,
            _chkBoostOverride, _cmbBoostMode,
            _chkEppOverride, _eppSlider,
            _chkStateOverride, _minStateSlider, _maxStateSlider,
            _chkFreqOverride, _maxFreqSlider,
            btnApplyWin, btnResetDefaults
        ]);
        stack.Controls.Add(winCard, 0, 0);

        // Card 2: ASUS Firmware ACPI PL1/PL2 Power Limits (UX5406AA 28W / 57W)
        var acpiCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 198,
            Margin = new Padding(0, 0, 0, 8)
        };

        var acpiTitle = new Label
        {
            Text = "ASUS Firmware CPU Wattage Limits — SPL (PL1) & sPPT (PL2)",
            Font = Theme.FontSubheading,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 12)
        };

        _acpiPowerStatusLabel = new Label
        {
            Text = "UX5406AA stock envelope: 28 W sustained (PL1) / 57 W short burst (PL2). Probing BIOS support...",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 34)
        };

        _chkApplyAcpiLimits = new CheckBox
        {
            Text = "Apply custom ASUS ACPI PL1 / PL2 limits (0x001200A3 / 0x001200A0)",
            Font = Theme.FontBody,
            ForeColor = Theme.AccentAmber,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 60)
        };

        _pl1Slider = new SliderRow("SPL / PL1 — Sustained CPU Power", Ux5406AaHardwareSpecs.SafeMinPl1Watts, Ux5406AaHardwareSpecs.SafeMaxPl1Watts, 28, v => $"{v} W", 2)
        {
            Dock = DockStyle.None,
            Location = new Point(14, 90),
            Size = new Size(345, 46)
        };
        _pl2Slider = new SliderRow("sPPT / PL2 — Short-Burst CPU Power", Ux5406AaHardwareSpecs.SafeMinPl2Watts, Ux5406AaHardwareSpecs.SafeMaxPl2Watts, 57, v => $"{v} W", 5)
        {
            Dock = DockStyle.None,
            Location = new Point(380, 90),
            Size = new Size(354, 46),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        _pl1Slider.ValueChanged += (_, _) =>
        {
            if (_pl2Slider.Value < _pl1Slider.Value)
                _pl2Slider.Value = _pl1Slider.Value;
        };

        _chkApplyAcpiLimits.CheckedChanged += (_, _) =>
        {
            _pl1Slider.SliderEnabled = _chkApplyAcpiLimits.Checked;
            _pl2Slider.SliderEnabled = _chkApplyAcpiLimits.Checked;
        };

        var btnApplyAcpi = new ZenButton("Apply Power Limits", primary: true, Theme.AccentAmber)
        {
            Location = new Point(14, 150),
            Width = 165,
            Height = 32
        };
        btnApplyAcpi.Click += (_, _) => EmitApply();

        acpiCard.Controls.AddRange([acpiTitle, _acpiPowerStatusLabel, _chkApplyAcpiLimits, _pl1Slider, _pl2Slider, btnApplyAcpi]);
        stack.Controls.Add(acpiCard, 0, 1);

        Controls.Add(stack);
    }

    public void LoadState(ThermalMode activeMode, CpuSettings settings, HardwareCapabilities caps)
    {
        _suppress = true;
        try
        {
            _editing = settings.Clone();
            _headerLabel.Text = $"CPU Power, Turbo Boost & Intel HWP — {Ux5406AaHardwareSpecs.Modes[activeMode].Name} Profile";
            LoadValuesToControls();

            bool acpiPowerSupported = caps.SupportsAcpiPl1 || caps.SupportsAcpiPl2;
            _acpiPowerStatusLabel.Text = acpiPowerSupported
                ? "ASUS ACPI PL1/PL2 endpoints detected! UX5406AA safe envelope: 8–35 W sustained / 15–65 W burst."
                : "Endpoints 0x001200A3/A0 are not exposed on this Zenbook BIOS (power limits are tied to Whisper/Standard/Performance presets).";
            _chkApplyAcpiLimits.Enabled = acpiPowerSupported;
            if (!acpiPowerSupported)
            {
                _chkApplyAcpiLimits.Checked = false;
                _pl1Slider.SliderEnabled = false;
                _pl2Slider.SliderEnabled = false;
            }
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

        _chkApplyAcpiLimits.Checked = _editing.ApplyAcpiPowerLimits;
        _pl1Slider.Value = _editing.Pl1SustainedWatts;
        _pl2Slider.Value = _editing.Pl2ShortBurstWatts;
        _pl1Slider.SliderEnabled = _editing.ApplyAcpiPowerLimits;
        _pl2Slider.SliderEnabled = _editing.ApplyAcpiPowerLimits;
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
        _editing.ApplyAcpiPowerLimits = _chkApplyAcpiLimits.Checked;
        _editing.Pl1SustainedWatts = _pl1Slider.Value;
        _editing.Pl2ShortBurstWatts = Math.Max(_pl1Slider.Value, _pl2Slider.Value);

        CpuSettingsApplyRequested?.Invoke(this, _editing.Clone());
    }

    private static ComboBox CreateDarkCombo(Point location, int width) => new()
    {
        Location = location,
        Width = width,
        DropDownStyle = ComboBoxStyle.DropDownList,
        BackColor = Theme.BgInput,
        ForeColor = Theme.TextPrimary,
        FlatStyle = FlatStyle.Flat,
        Font = Theme.FontBody
    };
}
