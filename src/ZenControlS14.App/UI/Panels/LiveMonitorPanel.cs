using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

/// <summary>
/// Dedicated Live Monitor tab: full-size rolling thermal/fan history chart plus detailed live sensor breakdown.
/// </summary>
public sealed class LiveMonitorPanel : UserControl
{
    private readonly TelemetryChart _chart;
    private readonly Dictionary<string, Label> _valueLabels = new();

    public LiveMonitorPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.BgWindow;
        Padding = new Padding(22, 16, 22, 18);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.BgWindow
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));

        // Top: Large full-width rolling Telemetry Chart
        _chart = new TelemetryChart
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 14)
        };
        root.Controls.Add(_chart, 0, 0);

        // Bottom: 2-column detailed sensor readout cards
        var bottomGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.BgWindow
        };
        bottomGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        bottomGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        bottomGrid.Controls.Add(BuildSensorCard("Thermal & Cooling Sensors", [
            ("cpu_temp", "CPU Package Temp"),
            ("aux_temp", "Secondary / Aux Temp"),
            ("fan1", "Primary Fan 1 (CPU)"),
            ("fan2", "Secondary Fan 2 (Aux)"),
            ("fan_src", "Fan RPM Sensor Source")
        ], new Padding(0, 0, 8, 0)), 0, 0);

        bottomGrid.Controls.Add(BuildSensorCard("CPU & Power Telemetry", [
            ("cpu_watts", "CPU Package Power (EMI RAPL)"),
            ("cpu_clock", "Live Peak CPU Frequency"),
            ("cpu_load", "Total CPU Utilization"),
            ("cpu_boost", "Windows Power / CPU Boost"),
            ("battery", "Battery State & Rate")
        ], new Padding(8, 0, 0, 0)), 1, 0);

        root.Controls.Add(bottomGrid, 0, 1);
        Controls.Add(root);
    }

    private RoundedCardPanel BuildSensorCard(string title, (string Key, string Label)[] rows, Padding margin)
    {
        var card = new RoundedCardPanel
        {
            Dock = DockStyle.Fill,
            Margin = margin
        };

        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = rows.Length + 1,
            BackColor = Theme.BgCard
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var hdr = UiFactory.Heading(title);
        hdr.Margin = new Padding(0, 0, 0, 8);
        tbl.Controls.Add(hdr, 0, 0);
        tbl.SetColumnSpan(hdr, 2);

        for (int i = 0; i < rows.Length; i++)
        {
            tbl.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / rows.Length));
            var (key, label) = rows[i];

            var kLbl = new Label
            {
                Text = label,
                Font = Theme.FontBody,
                ForeColor = Theme.TextSecondary,
                BackColor = Theme.BgCard,
                Tag = ThemeRole.TextSecondary,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };

            var vLbl = new Label
            {
                Text = "--",
                Font = new Font("Consolas", 10f, FontStyle.Bold),
                ForeColor = Theme.TextPrimary,
                BackColor = Theme.BgCard,
                Tag = ThemeRole.TextPrimary,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight
            };

            _valueLabels[key] = vLbl;
            tbl.Controls.Add(kLbl, 0, i + 1);
            tbl.Controls.Add(vLbl, 1, i + 1);
        }

        card.Controls.Add(tbl);
        return card;
    }

    public void UpdateTelemetry(TelemetrySnapshot snap)
    {
        _chart.PushSample(snap.CpuTempC, snap.PrimaryFanRpm);

        SetVal("cpu_temp", snap.CpuTempC.HasValue ? $"{snap.CpuTempC:F1} °C" : "-- °C", Theme.ColorForTemperature(snap.CpuTempC));
        SetVal("aux_temp", snap.SecondaryTempC.HasValue ? $"{snap.SecondaryTempC:F1} °C" : "N/A", Theme.TextPrimary);
        SetVal("fan1", snap.PrimaryFanRpm.HasValue ? $"{snap.PrimaryFanRpm:N0} RPM" : "-- RPM", Theme.AccentCyan);
        SetVal("fan2", snap.SecondaryFanRpm.HasValue ? $"{snap.SecondaryFanRpm:N0} RPM" : "-- RPM", Theme.AccentViolet);
        SetVal("fan_src", snap.FanSensorSource ?? "--", snap.FanSensorSource == "Unavailable" ? Theme.AccentAmber : Theme.AccentEmerald);

        SetVal("cpu_watts", snap.CpuPackageWatts.HasValue ? $"{snap.CpuPackageWatts:F1} W" : "N/A", Theme.AccentAmber);
        SetVal("cpu_clock", snap.CpuClockMhz.HasValue ? $"{snap.CpuClockMhz / 1000.0:F2} GHz ({snap.CpuClockMhz} MHz)" : "--", Theme.TextPrimary);
        SetVal("cpu_load", snap.CpuUsagePercent.HasValue ? $"{snap.CpuUsagePercent:F1}%" : "--", Theme.TextPrimary);
        string boostStr = snap.ActiveCpuBoost.HasValue ? $"{snap.ActiveWindowsPowerMode} · {snap.ActiveCpuBoost}" : (snap.ActiveWindowsPowerMode ?? "--");
        SetVal("cpu_boost", boostStr, Theme.TextSecondary);

        string batStr = snap.BatteryPercent.HasValue ? $"{snap.BatteryPercent}%" : (snap.OnAcPower ? "AC" : "DC");
        if (snap.BatteryRateWatts.HasValue && Math.Abs(snap.BatteryRateWatts.Value) >= 0.2)
            batStr += snap.BatteryRateWatts.Value > 0 ? $" (+{snap.BatteryRateWatts:F1} W)" : $" ({snap.BatteryRateWatts:F1} W)";
        else
            batStr += snap.OnAcPower ? " (AC)" : " (Battery)";
        SetVal("battery", batStr, snap.OnAcPower ? Theme.AccentEmerald : Theme.AccentAmber);
    }

    private void SetVal(string key, string value, Color color)
    {
        if (_valueLabels.TryGetValue(key, out var lbl))
        {
            lbl.Text = value;
            lbl.ForeColor = color;
        }
    }
}
