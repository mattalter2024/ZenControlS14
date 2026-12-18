using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

/// <summary>
/// Overview tab: spacious 2x2 Thermal Mode selector, 4 live telemetry tiles, and Battery Health Charge Cap.
/// </summary>
public sealed class DashboardPanel : UserControl
{
    private readonly Dictionary<ThermalMode, ModeCardButton> _modeCards = new();
    private readonly MetricTile _tempTile;
    private readonly MetricTile _fanTile;
    private readonly MetricTile _cpuTile;
    private readonly MetricTile _powerTile;
    private readonly Dictionary<int, ZenButton> _batteryLimitButtons = new();
    private readonly Label _batteryStatusLabel;
    private readonly Label _statusBanner;

    public event EventHandler<ThermalMode>? ModeSelected;
    public event EventHandler<int>? BatteryLimitSelected;

    public DashboardPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.BgWindow;
        Padding = new Padding(22, 16, 22, 18);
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

        // Status banner
        var statusCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(14, 10, 14, 10),
            Margin = new Padding(0, 0, 0, 16)
        };
        _statusBanner = new Label
        {
            Text = "Ready — ASUS Zenbook S 14 (UX5406AA)",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            MaximumSize = new Size(920, 0),
            Dock = DockStyle.Fill
        };
        statusCard.Controls.Add(_statusBanner);
        layout.Controls.Add(statusCard, 0, 0);

        // Section 1: 2x2 Thermal Mode Grid (spacious at every DPI scaling)
        layout.Controls.Add(UiFactory.SectionCaption("Thermal & Acoustic Profile"), 0, 1);

        var modeGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Theme.BgWindow,
            Margin = new Padding(0, 0, 0, 18)
        };
        modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        modeGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 88f));
        modeGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 88f));

        var orderedModes = new[] { ThermalMode.Whisper, ThermalMode.Standard, ThermalMode.Performance, ThermalMode.FullSpeed };
        for (int i = 0; i < orderedModes.Length; i++)
        {
            ThermalMode mode = orderedModes[i];
            int col = i % 2;
            int row = i / 2;
            var card = new ModeCardButton(Ux5406AaHardwareSpecs.Modes[mode])
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(col == 0 ? 0 : 6, row == 0 ? 0 : 6, col == 1 ? 0 : 6, row == 1 ? 0 : 6)
            };
            card.Click += (_, _) => ModeSelected?.Invoke(this, mode);
            _modeCards[mode] = card;
            modeGrid.Controls.Add(card, col, row);
        }
        layout.Controls.Add(modeGrid, 0, 2);

        // Section 2: Live Hardware Telemetry (2x2 spacious grid)
        layout.Controls.Add(UiFactory.SectionCaption("Live Hardware Summary"), 0, 3);

        var tileGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Theme.BgWindow,
            Margin = new Padding(0, 0, 0, 18)
        };
        for (int i = 0; i < 4; i++)
            tileGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        tileGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 108f));

        _tempTile = new MetricTile("CPU Temp", "-- °C", "Secondary: -- °C", Theme.AccentAmber)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 6, 0)
        };
        _fanTile = new MetricTile("Dual Fans", "-- RPM", "Fan 2: -- RPM", Theme.AccentCyan)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(6, 0, 6, 0)
        };
        _cpuTile = new MetricTile("CPU Package", "-- W", "-- GHz · --% load", Theme.AccentViolet)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(6, 0, 6, 0)
        };
        _powerTile = new MetricTile("Power & Battery", "--%", "Detecting AC/DC...", Theme.AccentEmerald)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(6, 0, 0, 0)
        };

        tileGrid.Controls.Add(_tempTile, 0, 0);
        tileGrid.Controls.Add(_fanTile, 1, 0);
        tileGrid.Controls.Add(_cpuTile, 2, 0);
        tileGrid.Controls.Add(_powerTile, 3, 0);
        layout.Controls.Add(tileGrid, 0, 4);

        // Section 3: Battery Health Charge Cap
        layout.Controls.Add(UiFactory.SectionCaption("Battery Care (ASUS 0x00120057)"), 0, 5);

        var batteryCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, 8)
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
            Margin = new Padding(12, 4, 0, 0)
        };

        foreach (int limit in new[] { 60, 80, 100 })
        {
            int cap = limit;
            var btn = new ZenButton($"{limit}%", primary: false, Theme.AccentEmerald)
            {
                MinimumSize = new Size(68, 34),
                Margin = new Padding(6, 0, 0, 0)
            };
            btn.Click += (_, _) => BatteryLimitSelected?.Invoke(this, cap);
            _batteryLimitButtons[limit] = btn;
            btnFlow.Controls.Add(btn);
        }

        batLayout.Controls.Add(batTextStack, 0, 0);
        batLayout.Controls.Add(btnFlow, 1, 0);
        batteryCard.Controls.Add(batLayout);

        layout.Controls.Add(batteryCard, 0, 6);
        Controls.Add(layout);
    }

    public void SetActiveMode(ThermalMode mode)
    {
        foreach (var (m, card) in _modeCards)
            card.Selected = m == mode;
    }

    public void SetBatteryLimit(int percent, bool supported)
    {
        foreach (var (limit, btn) in _batteryLimitButtons)
        {
            bool active = limit == percent;
            btn.BackColor = active ? Color.FromArgb(20, 74, 58) : Theme.BgCardHover;
            btn.FlatAppearance.BorderColor = active ? Theme.AccentEmerald : Theme.Border;
            btn.Enabled = supported;
        }
        _batteryStatusLabel.Text = supported
            ? $"Active charge cap: {percent}% · Helps preserve 77 Wh battery longevity on AC."
            : "Endpoint 0x00120057 not reported by current firmware.";
    }

    public void SetStatusBanner(string text, Color? accentColor = null)
    {
        _statusBanner.Text = text;
        _statusBanner.ForeColor = accentColor ?? Theme.TextSecondary;
    }

    public void UpdateTelemetry(TelemetrySnapshot snap)
    {
        string tempText = snap.CpuTempC.HasValue ? $"{snap.CpuTempC:F0} °C" : "-- °C";
        string auxText = snap.SecondaryTempC.HasValue ? $"Secondary: {snap.SecondaryTempC:F0} °C" : "ACPI Thermal Zone";
        _tempTile.UpdateMetric(tempText, auxText, Theme.ColorForTemperature(snap.CpuTempC));

        string f1 = snap.PrimaryFanRpm.HasValue ? $"{snap.PrimaryFanRpm:N0} RPM" : "-- RPM";
        string f2 = snap.SecondaryFanRpm.HasValue ? $"Fan 2: {snap.SecondaryFanRpm:N0} RPM" : "Fan 2: -- RPM";
        _fanTile.UpdateMetric(f1, f2, Theme.AccentCyan);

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
