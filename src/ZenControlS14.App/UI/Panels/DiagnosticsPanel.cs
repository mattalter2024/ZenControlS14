using System.Drawing;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Hardware;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

public sealed class DiagnosticsPanel : UserControl
{
    private readonly Label _identityLabel;
    private readonly ListView _capsList;
    private readonly ListView _scanList;
    private readonly ProgressBar _progressBar;
    private readonly Label _scanStatusLabel;
    private readonly ZenButton _btnQuickScan;
    private readonly ZenButton _btnFullScan;
    private readonly ZenButton _btnExport;

    private AsusAcpiProtocol? _acpi;
    private HardwareCapabilities? _caps;
    private IReadOnlyList<AcpiScanEntry> _lastEntries = [];
    private CancellationTokenSource? _scanCts;

    public DiagnosticsPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.BgWindow;
        Padding = new Padding(20, 14, 20, 16);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.BgWindow
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 225f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Top Card: Hardware Identity & Probed Capability Matrix
        var capCard = new RoundedCardPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 12)
        };

        var capTitle = new Label
        {
            Text = "UX5406AA Hardware & ATKACPI Capability Matrix",
            Font = Theme.FontHeading,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 10)
        };

        _identityLabel = new Label
        {
            Text = "Model: Detecting...",
            Font = Theme.FontSmall,
            ForeColor = Theme.AccentCyan,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 34)
        };

        _capsList = new ListView
        {
            View = View.Details,
            FullRowSelect = true,
            GridLines = false,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            BackColor = Theme.BgInput,
            ForeColor = Theme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.FontMono,
            Location = new Point(14, 58),
            Size = new Size(740, 142),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        _capsList.Columns.Add("Capability", 280);
        _capsList.Columns.Add("Endpoint", 130);
        _capsList.Columns.Add("Status", 300);

        capCard.Controls.AddRange([capTitle, _identityLabel, _capsList]);
        root.Controls.Add(capCard, 0, 0);

        // Bottom Card: Live ATKACPI Diagnostic Endpoint Scanner
        var scanCard = new RoundedCardPanel
        {
            Dock = DockStyle.Fill
        };

        var scanTitle = new Label
        {
            Text = "Read-Only ATKACPI Endpoint Scanner (DSTS Probe)",
            Font = Theme.FontSubheading,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 10)
        };

        _btnQuickScan = new ZenButton("Quick Scan (Thermal/Fan/Power)", primary: true, Theme.AccentCyan)
        {
            Location = new Point(14, 34),
            Width = 220,
            Height = 30
        };
        _btnFullScan = new ZenButton("Full Scan (0x0000..0x0016)")
        {
            Location = new Point(242, 34),
            Width = 185,
            Height = 30
        };
        _btnExport = new ZenButton("Export Report", primary: false, Theme.AccentEmerald)
        {
            Location = new Point(435, 34),
            Width = 120,
            Height = 30,
            Enabled = false
        };

        _progressBar = new ProgressBar
        {
            Location = new Point(568, 40),
            Size = new Size(185, 18),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Style = ProgressBarStyle.Continuous
        };

        _scanStatusLabel = new Label
        {
            Text = "Run a read-only DSTS probe to inspect every ACPI endpoint exposed by your UX5406AA BIOS.",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 70)
        };

        _scanList = new ListView
        {
            View = View.Details,
            FullRowSelect = true,
            BackColor = Theme.BgInput,
            ForeColor = Theme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.FontMono,
            Location = new Point(14, 92),
            Size = new Size(740, 210),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        _scanList.Columns.Add("Endpoint", 105);
        _scanList.Columns.Add("Category", 95);
        _scanList.Columns.Add("Name", 270);
        _scanList.Columns.Add("Decoded Response", 250);

        _btnQuickScan.Click += async (_, _) => await RunScanAsync(fullRange: false);
        _btnFullScan.Click += async (_, _) => await RunScanAsync(fullRange: true);
        _btnExport.Click += (_, _) => ExportReport();

        scanCard.Controls.AddRange([scanTitle, _btnQuickScan, _btnFullScan, _btnExport, _progressBar, _scanStatusLabel, _scanList]);
        root.Controls.Add(scanCard, 0, 1);

        Controls.Add(root);
    }

    public void Bind(AsusAcpiProtocol acpi, HardwareCapabilities caps)
    {
        _acpi = acpi;
        _caps = caps;

        string conn = caps.IsSimulated
            ? @"SIMULATED (\\.\ATKACPI not found)"
            : (caps.AcpiConnected ? @"CONNECTED (\\.\ATKACPI)" : "DISCONNECTED");

        _identityLabel.Text = $"Model: {caps.SystemModel}  |  CPU: {caps.ProcessorName}  |  BIOS: {caps.BiosVersion}  |  ACPI: {conn}";

        _capsList.Items.Clear();
        AddCapRow("Thermal Mode Control", caps.ActiveModeEndpointName, caps.SupportsVivoThermalMode || caps.SupportsRogThermalMode);
        AddCapRow("Primary CPU Fan RPM", "0x00110013", caps.SupportsPrimaryFanRpm);
        AddCapRow("Secondary Aux Fan RPM", "0x00110014", caps.SupportsSecondaryFanRpm);
        AddCapRow("Custom CPU Fan Curve (16B)", "0x00110024", caps.SupportsCustomCpuFanCurve);
        AddCapRow("Custom Aux Fan Curve (16B)", "0x00110025", caps.SupportsCustomAuxFanCurve);
        AddCapRow("2026 Fan Hysteresis", "0x00110034", caps.SupportsFanHysteresis);
        AddCapRow("ACPI CPU Temp Sensor", "0x00120094", caps.SupportsAcpiCpuTemp);
        AddCapRow("Battery Health Charge Cap", "0x00120057", caps.SupportsBatteryLimit);
        AddCapRow("ACPI Sustained Power (PL1/SPL)", "0x001200A3", caps.SupportsAcpiPl1);
        AddCapRow("ACPI Short-Burst Power (PL2/sPPT)", "0x001200A0", caps.SupportsAcpiPl2);
    }

    private void AddCapRow(string label, string endpoint, bool supported)
    {
        var item = new ListViewItem(label);
        item.SubItems.Add(endpoint);
        item.SubItems.Add(supported ? "Supported" : "Not reported");
        item.ForeColor = supported ? Theme.AccentEmerald : Theme.TextMuted;
        _capsList.Items.Add(item);
    }

    private async Task RunScanAsync(bool fullRange)
    {
        if (_acpi is null) return;

        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;

        _btnQuickScan.Enabled = false;
        _btnFullScan.Enabled = false;
        _btnExport.Enabled = false;
        _progressBar.Value = 0;
        _scanList.Items.Clear();
        _scanStatusLabel.Text = fullRange
            ? "Scanning all 5,888 ASUS ACPI endpoints (0x00000000..0x001600FF)..."
            : "Scanning ASUS thermal, fan, sensor, and power endpoints...";

        var progress = new Progress<int>(p => _progressBar.Value = Math.Clamp(p, 0, 100));

        try
        {
            var results = await Task.Run(() => _acpi.ScanEndpoints(fullRange, progress, ct), ct);
            _lastEntries = results;

            _scanList.BeginUpdate();
            foreach (var entry in results)
            {
                var item = new ListViewItem($"0x{entry.DeviceId:X8}");
                item.SubItems.Add(entry.Category);
                item.SubItems.Add(entry.KnownName);
                item.SubItems.Add(entry.DecodedSummary);
                item.ForeColor = AsusAcpiConstants.KnownEndpoints.ContainsKey(entry.DeviceId)
                    ? Theme.TextPrimary
                    : Theme.TextSecondary;
                _scanList.Items.Add(item);
            }
            _scanList.EndUpdate();

            _scanStatusLabel.Text = $"Scan complete: {results.Count} responding ACPI endpoint(s) discovered.";
            _btnExport.Enabled = results.Count > 0;
        }
        catch (OperationCanceledException)
        {
            _scanStatusLabel.Text = "Scan cancelled.";
        }
        catch (Exception ex)
        {
            _scanStatusLabel.Text = $"Scan error: {ex.Message}";
        }
        finally
        {
            _btnQuickScan.Enabled = true;
            _btnFullScan.Enabled = true;
        }
    }

    private void ExportReport()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Export UX5406AA ATKACPI Diagnostic Report",
            Filter = "Text Report (*.txt)|*.txt|JSON Report (*.json)|*.json",
            FileName = $"UX5406AA_ACPI_Report_{DateTime.Now:yyyyMMdd_HHmm}.txt"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        if (dialog.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            var payload = new
            {
                GeneratedUtc = DateTime.UtcNow,
                Capabilities = _caps,
                Endpoints = _lastEntries.Select(e => new
                {
                    DeviceId = $"0x{e.DeviceId:X8}",
                    e.Category,
                    e.KnownName,
                    e.ScalarValue,
                    e.DecodedSummary,
                    RawHex = BitConverter.ToString(e.RawBuffer)
                })
            };
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
            var sb = new StringBuilder();
            sb.AppendLine("==========================================================");
            sb.AppendLine(" ZenControl S14 — ASUS Zenbook S 14 (UX5406AA) ACPI Report");
            sb.AppendLine($" Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            if (_caps is not null)
            {
                sb.AppendLine($" Model:     {_caps.SystemModel}");
                sb.AppendLine($" CPU:       {_caps.ProcessorName}");
                sb.AppendLine($" BIOS:      {_caps.BiosVersion}");
                sb.AppendLine($" Endpoint:  {_caps.ActiveModeEndpointName}");
            }
            sb.AppendLine("==========================================================");
            sb.AppendLine();
            foreach (var e in _lastEntries)
            {
                sb.AppendLine($"0x{e.DeviceId:X8}  [{e.Category,-10}]  {e.KnownName,-38}  =>  {e.DecodedSummary}");
            }
            File.WriteAllText(dialog.FileName, sb.ToString());
        }

        _scanStatusLabel.Text = $"Exported diagnostic report to {dialog.FileName}";
    }
}
