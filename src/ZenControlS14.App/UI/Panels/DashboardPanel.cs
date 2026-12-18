using System.Drawing;
using System.Text;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;
using ZenControlS14.Core.Services;

namespace ZenControlS14.App.UI.Panels;

/// <summary>
/// Overview tab: spacious 2x2 ASUS Thermal Mode selector, direct Windows Power Mode &amp; Plan switcher,
/// 2x2 live telemetry tiles, Unplugged Cooling Advisor, and Battery Health Charge Cap.
/// </summary>
public sealed class DashboardPanel : UserControl
{
    private readonly Dictionary<ThermalMode, ModeCardButton> _modeCards = new();
    private readonly Dictionary<string, ZenButton> _powerModeButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly ComboBox _cmbPowerPlan;
    private readonly Label _powerPlanStatusLabel;
    private readonly MetricTile _tempTile;
    private readonly MetricTile _fanTile;
    private readonly MetricTile _cpuTile;
    private readonly MetricTile _powerTile;

    // Unplugged Cooling Advisor card controls
    private readonly Label _coolingBadgeLabel;
    private readonly Label _coolingSummaryLabel;
    private readonly Label _coolingTipsLabel;
    private readonly ZenButton _btnApplyCoolBattery;
    private readonly ZenButton _btnArmAutoWhisper;
    private readonly ZenButton _btnRestoreWhisper;
    private string _lastAdviceSignature = string.Empty;

    private readonly Dictionary<int, ZenButton> _batteryLimitButtons = new();
    private readonly Label _batteryStatusLabel;
    private readonly Label _statusBanner;
    private readonly ZenButton _btnFanDiagShortcut;

    private IReadOnlyList<PowerPlanInfo> _powerPlans = [];
    private bool _suppressPlanEvent;

    public event EventHandler<ThermalMode>? ModeSelected;
    public event EventHandler<string>? WindowsPowerModeSelected;
    public event EventHandler<Guid>? WindowsPowerPlanSelected;
    public event EventHandler<int>? BatteryLimitSelected;
    public event EventHandler? OpenDiagnosticsRequested;
    public event EventHandler? ApplyCoolBatteryPresetRequested;
    public event EventHandler? ArmAutoWhisperRequested;
    public event EventHandler? RestoreWhisperDefaultsRequested;

    public DashboardPanel()
    {
        UiFactory.ConfigureDpiTab(this);
        AutoScroll = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Theme.BgWindow
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // 0) Status banner card
        var statusCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, 18)
        };
        var statusRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.BgCard
        };
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _statusBanner = new WrappingLabel
        {
            Text = "Ready — ASUS Zenbook S 14 (UX5406AA)",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 4, 12, 4)
        };
        _btnFanDiagShortcut = new ZenButton("Fan Diagnostics", primary: false, () => Theme.AccentAmber)
        {
            Visible = false,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(8, 0, 0, 0)
        };
        _btnFanDiagShortcut.Click += (_, _) => OpenDiagnosticsRequested?.Invoke(this, EventArgs.Empty);

        statusRow.Controls.Add(_statusBanner, 0, 0);
        statusRow.Controls.Add(_btnFanDiagShortcut, 1, 0);
        statusCard.Controls.Add(statusRow);
        layout.Controls.Add(statusCard, 0, 0);

        // 1) ASUS Thermal & Acoustic Profile (2x2 Mode Cards)
        layout.Controls.Add(UiFactory.SectionCaption("ASUS Thermal & Acoustic Profile"), 0, 1);

        var modeGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Theme.BgWindow,
            Margin = new Padding(0, 0, 0, 20)
        };
        modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        modeGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        modeGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var orderedModes = new[] { ThermalMode.Whisper, ThermalMode.Standard, ThermalMode.Performance, ThermalMode.FullSpeed };
        for (int i = 0; i < orderedModes.Length; i++)
        {
            ThermalMode mode = orderedModes[i];
            int col = i % 2;
            int row = i / 2;
            var card = new ModeCardButton(Ux5406AaHardwareSpecs.Modes[mode])
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(col == 0 ? 0 : 8, row == 0 ? 0 : 8, col == 1 ? 0 : 8, row == 1 ? 0 : 8)
            };
            card.Click += (_, _) => ModeSelected?.Invoke(this, mode);
            _modeCards[mode] = card;
            modeGrid.Controls.Add(card, col, row);
        }
        layout.Controls.Add(modeGrid, 0, 2);

        // 2) Direct Windows Power Mode & Power Plan Switcher
        layout.Controls.Add(UiFactory.SectionCaption("Windows 11 Power Mode & Power Plan"), 0, 3);

        var powerCard = new RoundedCardPanel();
        var powerStack = UiFactory.CreateCardStack(powerCard);

        powerStack.Controls.Add(UiFactory.Heading("Switch Windows Power Mode Instantly"), 0, 0);
        _powerPlanStatusLabel = UiFactory.Description("Applies Windows 11 Power Mode overlays and active Power Plan immediately.");
        powerStack.Controls.Add(_powerPlanStatusLabel, 0, 1);

        var winModeGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 2, 0, 14)
        };
        winModeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        winModeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        winModeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));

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
            winModeGrid.Controls.Add(btn, i, 0);
        }
        powerStack.Controls.Add(winModeGrid, 0, 2);

        var planRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.BgCard,
            Margin = new Padding(0)
        };
        planRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        planRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var lblPlan = new Label
        {
            Text = "Active Windows Power Plan:",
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
            if (_suppressPlanEvent) return;
            int idx = _cmbPowerPlan.SelectedIndex;
            if (idx >= 0 && idx < _powerPlans.Count)
                WindowsPowerPlanSelected?.Invoke(this, _powerPlans[idx].Guid);
        };

        planRow.Controls.Add(lblPlan, 0, 0);
        planRow.Controls.Add(_cmbPowerPlan, 1, 0);
        powerStack.Controls.Add(planRow, 0, 3);

        layout.Controls.Add(powerCard, 0, 4);

        // 3) Spacious 2x2 Live Hardware Telemetry Grid
        layout.Controls.Add(UiFactory.SectionCaption("Live Hardware Summary"), 0, 5);

        var tileGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Theme.BgWindow,
            Margin = new Padding(0, 0, 0, 20)
        };
        tileGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        tileGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        tileGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tileGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _tempTile = new MetricTile("CPU Temp", "-- °C", "Secondary: -- °C", Theme.AccentAmber)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 8, 8)
        };
        _fanTile = new MetricTile("Dual Fans", "-- RPM", "Fan 2: -- RPM", Theme.AccentCyan)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(8, 0, 0, 8)
        };
        _cpuTile = new MetricTile("CPU Package", "-- W", "-- GHz · --% load", Theme.AccentViolet)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 8, 8, 0)
        };
        _powerTile = new MetricTile("Power & Battery", "--%", "Detecting AC/DC...", Theme.AccentEmerald)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(8, 8, 0, 0)
        };

        tileGrid.Controls.Add(_tempTile, 0, 0);
        tileGrid.Controls.Add(_fanTile, 1, 0);
        tileGrid.Controls.Add(_cpuTile, 0, 1);
        tileGrid.Controls.Add(_powerTile, 1, 1);
        layout.Controls.Add(tileGrid, 0, 6);

        // 4) Unplugged Cooling Advisor Card
        layout.Controls.Add(UiFactory.SectionCaption("Unplugged Cooling Advisor"), 0, 7);

        var coolingCard = new RoundedCardPanel();
        var coolingStack = UiFactory.CreateCardStack(coolingCard);

        var coolingHeaderRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 0, 0, 6)
        };
        coolingHeaderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        coolingHeaderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var coolingTitle = UiFactory.Heading("Stay Cool While Unplugged");
        coolingTitle.Margin = new Padding(0, 2, 12, 0);

        _coolingBadgeLabel = new Label
        {
            Text = "Analyzing battery thermals...",
            Font = Theme.FontButtonBold,
            ForeColor = Theme.AccentCyan,
            BackColor = Theme.BgInput,
            Padding = new Padding(10, 5, 10, 5),
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0)
        };

        coolingHeaderRow.Controls.Add(coolingTitle, 0, 0);
        coolingHeaderRow.Controls.Add(_coolingBadgeLabel, 1, 0);
        coolingStack.Controls.Add(coolingHeaderRow, 0, 0);

        _coolingSummaryLabel = UiFactory.Description("Monitoring live temperature, wattage draw, and active power settings for battery cooling suggestions.");
        coolingStack.Controls.Add(_coolingSummaryLabel, 0, 1);

        _coolingTipsLabel = new WrappingLabel
        {
            Text = "• Waiting for live telemetry sample...",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            Tag = ThemeRole.TextPrimary,
            Margin = new Padding(0, 0, 0, 14)
        };
        coolingStack.Controls.Add(_coolingTipsLabel, 0, 2);

        var coolingActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 2, 0, 0)
        };

        _btnApplyCoolBattery = new ZenButton("Apply Cool Battery Mode", primary: true, () => Theme.AccentEmerald)
        {
            Margin = new Padding(0, 0, 10, 6)
        };
        _btnApplyCoolBattery.Click += (_, _) => ApplyCoolBatteryPresetRequested?.Invoke(this, EventArgs.Empty);

        _btnArmAutoWhisper = new ZenButton("Arm Auto-Whisper on Unplug", primary: false, () => Theme.AccentCyan)
        {
            Margin = new Padding(0, 0, 10, 6)
        };
        _btnArmAutoWhisper.Click += (_, _) => ArmAutoWhisperRequested?.Invoke(this, EventArgs.Empty);

        _btnRestoreWhisper = new ZenButton("Restore Stock Whisper")
        {
            Margin = new Padding(0, 0, 0, 6)
        };
        _btnRestoreWhisper.Click += (_, _) => RestoreWhisperDefaultsRequested?.Invoke(this, EventArgs.Empty);

        coolingActions.Controls.Add(_btnApplyCoolBattery);
        coolingActions.Controls.Add(_btnArmAutoWhisper);
        coolingActions.Controls.Add(_btnRestoreWhisper);
        coolingStack.Controls.Add(coolingActions, 0, 3);

        layout.Controls.Add(coolingCard, 0, 8);

        // 5) Battery Health Charge Cap
        layout.Controls.Add(UiFactory.SectionCaption("Battery Care (ASUS 0x00120057)"), 0, 9);

        var batteryCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, 10)
        };
        var batLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.BgCard
        };
        batLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        batLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var batTextStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Theme.BgCard
        };
        batTextStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        batTextStack.Controls.Add(UiFactory.Heading("Battery Health Charge Limit"), 0, 0);
        _batteryStatusLabel = UiFactory.Description("Protects your 77 Wh Li-Po battery longevity when docked on USB-C PD.");
        _batteryStatusLabel.Margin = new Padding(0);
        batTextStack.Controls.Add(_batteryStatusLabel, 0, 1);

        var btnFlow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Theme.BgCard,
            Anchor = AnchorStyles.Right | AnchorStyles.Top,
            Margin = new Padding(16, 6, 0, 0)
        };

        foreach (int limit in new[] { 60, 80, 100 })
        {
            int cap = limit;
            var btn = new ZenButton($"{limit}%", primary: false, () => Theme.AccentEmerald)
            {
                Margin = new Padding(8, 0, 0, 0)
            };
            btn.Click += (_, _) => BatteryLimitSelected?.Invoke(this, cap);
            _batteryLimitButtons[limit] = btn;
            btnFlow.Controls.Add(btn);
        }

        batLayout.Controls.Add(batTextStack, 0, 0);
        batLayout.Controls.Add(btnFlow, 1, 0);
        batteryCard.Controls.Add(batLayout);

        layout.Controls.Add(batteryCard, 0, 10);
        Controls.Add(layout);

        HandleCreated += (_, _) =>
        {
            statusCard.Margin = Dpi.Pad(0, 0, 0, 18, this);
            modeGrid.Margin = Dpi.Pad(0, 0, 0, 20, this);
            tileGrid.Margin = Dpi.Pad(0, 0, 0, 20, this);
            _cmbPowerPlan.Width = Dpi.Scale(320, this);
        };
    }

    public void SetActiveMode(ThermalMode mode)
    {
        foreach (var (m, card) in _modeCards)
            card.Selected = m == mode;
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

        _suppressPlanEvent = true;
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
            _powerPlanStatusLabel.Text = $"Active: {activeOverlayLabel} overlay · {activePlanName} power plan (changes apply immediately).";
        }
        finally
        {
            _suppressPlanEvent = false;
        }
    }

    public void UpdateCoolingAdvice(BatteryCoolingAdvice advice)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < advice.Tips.Count; i++)
        {
            var tip = advice.Tips[i];
            string prefix = tip.Severity switch
            {
                CoolingAdviceSeverity.Hot => "▲",
                CoolingAdviceSeverity.Warm => "•",
                CoolingAdviceSeverity.Optimal => "✓",
                _ => "›"
            };
            sb.Append(prefix).Append(' ').Append(tip.Title).Append(": ").Append(tip.Detail);
            if (i < advice.Tips.Count - 1)
                sb.Append("\n\n");
        }

        string tipsText = sb.ToString();
        string sig = $"{advice.Level}|{advice.BadgeText}|{advice.Summary}|{advice.CanApplyCoolPreset}|{advice.NeedsAutoSwitchSetup}|{tipsText}";
        if (sig == _lastAdviceSignature)
            return;
        _lastAdviceSignature = sig;

        Color badgeAccent = advice.Level switch
        {
            CoolingAdviceSeverity.Hot => Theme.AccentCoral,
            CoolingAdviceSeverity.Warm => Theme.AccentAmber,
            CoolingAdviceSeverity.Optimal => Theme.AccentEmerald,
            _ => Theme.AccentCyan
        };

        _coolingBadgeLabel.Text = advice.BadgeText;
        _coolingBadgeLabel.ForeColor = badgeAccent;
        _coolingBadgeLabel.BackColor = Theme.BgInput;
        _coolingSummaryLabel.Text = advice.Summary;
        _coolingTipsLabel.Text = tipsText;

        _btnApplyCoolBattery.Text = advice.IsUnplugged ? "Apply Cool Battery Mode Now" : "Pre-Tune Cool Battery Mode";
        _btnApplyCoolBattery.SetHighlight(advice.CanApplyCoolPreset, () => advice.Level == CoolingAdviceSeverity.Hot ? Theme.AccentAmber : Theme.AccentEmerald);
        _btnArmAutoWhisper.Visible = advice.NeedsAutoSwitchSetup;
    }

    public void SetBatteryLimit(int percent, bool supported)
    {
        foreach (var (limit, btn) in _batteryLimitButtons)
        {
            btn.SetHighlight(limit == percent, () => Theme.AccentEmerald);
            btn.Enabled = supported;
        }
        _batteryStatusLabel.Text = supported
            ? $"Active charge cap: {percent}% · Helps preserve 77 Wh battery longevity on AC."
            : "Endpoint 0x00120057 not reported by current firmware.";
    }

    public void SetStatusBanner(string text, Color? accentColor = null, bool showFanDiagnosticsButton = false)
    {
        _statusBanner.Text = text;
        _statusBanner.ForeColor = accentColor ?? Theme.TextSecondary;
        _btnFanDiagShortcut.Visible = showFanDiagnosticsButton;
    }

    public void UpdateTelemetry(TelemetrySnapshot snap)
    {
        string tempText = snap.CpuTempC.HasValue ? $"{snap.CpuTempC:F0} °C" : "-- °C";
        string auxText = snap.SecondaryTempC.HasValue ? $"Secondary: {snap.SecondaryTempC:F0} °C" : "ACPI Thermal Zone";
        _tempTile.UpdateMetric(tempText, auxText, Theme.ColorForTemperature(snap.CpuTempC));

        string f1 = snap.PrimaryFanRpm.HasValue ? $"{snap.PrimaryFanRpm:N0} RPM" : "-- RPM";
        string f2 = snap.SecondaryFanRpm.HasValue
            ? $"Fan 2: {snap.SecondaryFanRpm:N0} RPM"
            : (snap.FanSensorSource == "Unavailable" ? "Not exposed · see Diagnostics" : "Fan 2: -- RPM");
        _fanTile.UpdateMetric(f1, f2, snap.PrimaryFanRpm.HasValue ? Theme.AccentCyan : Theme.AccentAmber);

        string cpuMain = snap.CpuPackageWatts.HasValue
            ? $"{snap.CpuPackageWatts:F1} W"
            : (snap.CpuUsagePercent.HasValue ? $"{snap.CpuUsagePercent:F0}%" : "--");
        string clockPart = snap.CpuClockMhz.HasValue ? $"{snap.CpuClockMhz / 1000.0:F2} GHz" : "-- GHz";
        string loadPart = snap.CpuUsagePercent.HasValue ? $"{snap.CpuUsagePercent:F0}% load" : "--% load";
        _cpuTile.UpdateMetric(cpuMain, $"{clockPart} · {loadPart}", Theme.AccentViolet);

        string batMain = snap.BatteryPercent.HasValue ? $"{snap.BatteryPercent}%" : (snap.OnAcPower ? "AC" : "DC");
        string rateStr = snap.BatteryRateWatts.HasValue && Math.Abs(snap.BatteryRateWatts.Value) >= 0.2
            ? (snap.BatteryRateWatts.Value > 0 ? $"+{snap.BatteryRateWatts:F1} W charging" : $"{snap.BatteryRateWatts:F1} W draw")
            : (snap.OnAcPower ? "Plugged in (AC)" : "On Battery");
        _powerTile.UpdateMetric(batMain, rateStr, snap.OnAcPower ? Theme.AccentEmerald : Theme.AccentAmber);
    }
}
