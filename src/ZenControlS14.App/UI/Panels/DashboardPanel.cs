using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

public sealed class DashboardPanel : UserControl
{
    private readonly Dictionary<ThermalMode, ModeCardButton> _modeCards = new();
    private readonly MetricTile _tempTile;
    private readonly MetricTile _fanTile;
    private readonly MetricTile _cpuTile;
    private readonly MetricTile _powerTile;
    private readonly TelemetryChart _chart;
    private readonly Dictionary<int, ZenButton> _batteryLimitButtons = new();
    private readonly Label _batteryStatusLabel;
    private readonly Label _statusBanner;

    public event EventHandler<ThermalMode>? ModeSelected;
    public event EventHandler<int>? BatteryLimitSelected;

    public DashboardPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.BgWindow;
        Padding = new Padding(20, 14, 20, 16);
        AutoScroll = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            BackColor = Theme.BgWindow
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // Status / Simulation notice banner (hidden unless needed or shows last apply status)
        _statusBanner = new Label
        {
            Text = "Ready — ASUS Zenbook S 14 (UX5406AA)",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Padding = new Padding(12, 8, 12, 8),
            Dock = DockStyle.Top,
            Height = 32,
            Margin = new Padding(0, 0, 0, 12)
        };
        layout.Controls.Add(_statusBanner, 0, 0);

        // Section 1: Thermal Mode Cards
        var modeHeading = new Label
        {
            Text = "THERMAL & ACOUSTIC PROFILE",
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            ForeColor = Theme.TextSecondary,
            AutoSize = true,
            Margin = new Padding(2, 0, 0, 8)
        };
        layout.Controls.Add(modeHeading, 0, 1);

        var modeGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 82,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Theme.BgWindow,
            Margin = new Padding(0, 0, 0, 14)
        };
        for (int i = 0; i < 4; i++)
            modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

        int col = 0;
        foreach (ThermalMode mode in new[] { ThermalMode.Whisper, ThermalMode.Standard, ThermalMode.Performance, ThermalMode.FullSpeed })
        {
            var spec = Ux5406AaHardwareSpecs.Modes[mode];
            var card = new ModeCardButton(spec)
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(col == 0 ? 0 : 5, 0, col == 3 ? 0 : 5, 0)
            };
            ThermalMode captured = mode;
            card.Click += (_, _) => ModeSelected?.Invoke(this, captured);
            _modeCards[mode] = card;
            modeGrid.Controls.Add(card, col++, 0);
        }
        layout.Controls.Add(modeGrid, 0, 2);

        // Section 2: Live Telemetry Metric Tiles
        var sensorHeading = new Label
        {
            Text = "LIVE HARDWARE TELEMETRY",
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            ForeColor = Theme.TextSecondary,
            AutoSize = true,
            Margin = new Padding(2, 0, 0, 8)
        };
        layout.Controls.Add(sensorHeading, 0, 3);

        var tileGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 104,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Theme.BgWindow,
            Margin = new Padding(0, 0, 0, 14)
        };
        for (int i = 0; i < 4; i++)
            tileGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

        _tempTile = new MetricTile("CPU Temp", "-- °C", "Aux: -- °C", Theme.AccentAmber)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 5, 0)
        };
        _fanTile = new MetricTile("Dual Fans", "-- RPM", "Fan 2: -- RPM", Theme.AccentCyan)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(5, 0, 5, 0)
        };
        _cpuTile = new MetricTile("CPU Package", "-- W", "-- MHz · --% load", Theme.AccentViolet)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(5, 0, 5, 0)
        };
        _powerTile = new MetricTile("Power & Battery", "--%", "Detecting AC/DC...", Theme.AccentEmerald)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(5, 0, 0, 0)
        };

        tileGrid.Controls.Add(_tempTile, 0, 0);
        tileGrid.Controls.Add(_fanTile, 1, 0);
        tileGrid.Controls.Add(_cpuTile, 2, 0);
        tileGrid.Controls.Add(_powerTile, 3, 0);
        layout.Controls.Add(tileGrid, 0, 4);

        // Section 3: Rolling Sparkline Chart
        _chart = new TelemetryChart
        {
            Dock = DockStyle.Top,
            Height = 185,
            Margin = new Padding(0, 0, 0, 14)
        };
        layout.Controls.Add(_chart, 0, 5);

        // Section 4: Battery Care Charge Limit Card (0x00120057)
        var batteryCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 76,
            Margin = new Padding(0, 0, 0, 8)
        };

        var batTitle = new Label
        {
            Text = "Battery Health Charge Limit (ASUS 0x00120057)",
            Font = Theme.FontSubheading,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 14)
        };

        _batteryStatusLabel = new Label
        {
            Text = "Protects your 77 Wh Li-Po battery when docked on USB-C PD",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 38)
        };

        var btnFlow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            BackColor = Theme.BgCard,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(540, 21)
        };

        foreach (int limit in new[] { 60, 80, 100 })
        {
            int cap = limit;
            var btn = new ZenButton($"{limit}%", primary: false, Theme.AccentEmerald)
            {
                Width = 68,
                Height = 32,
                Margin = new Padding(4, 0, 0, 0)
            };
            btn.Click += (_, _) => BatteryLimitSelected?.Invoke(this, cap);
            _batteryLimitButtons[limit] = btn;
            btnFlow.Controls.Add(btn);
        }

        batteryCard.Controls.Add(batTitle);
        batteryCard.Controls.Add(_batteryStatusLabel);
        batteryCard.Controls.Add(btnFlow);
        batteryCard.Resize += (_, _) =>
        {
            btnFlow.Location = new Point(Math.Max(310, batteryCard.Width - btnFlow.Width - 16), 21);
        };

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
            ? $"Active charge cap: {percent}% · Helps preserve 77 Wh battery longevity on AC"
            : "Endpoint 0x00120057 not reported by current firmware";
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

        _chart.PushSample(snap.CpuTempC, snap.PrimaryFanRpm);
    }
}
