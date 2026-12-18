using System.Drawing;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Hardware;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

/// <summary>
/// Diagnostics tab cleanly split into two sub-tabs:
/// 1) Hardware Capabilities (System Identity + Probed UX5406AA Endpoint Matrix + Copy Fan Diagnostics)
/// 2) ACPI Endpoint Scanner (Quick/Full DSTS probe + Export .txt/.json)
/// </summary>
public sealed class DiagnosticsPanel : UserControl
{
    private readonly ZenTabBar _subTabs;
    private readonly Panel _subHost;

    // Sub-tab 1: Capabilities
    private readonly Panel _capsPage;
    private readonly Label _identityLabel;
    private readonly ZenButton _btnCopyFanDiag;
    private readonly ZenButton _btnRestartAdmin;
    private readonly Label _diagFeedbackLabel;
    private readonly ListView _capsList;

    // Sub-tab 2: Endpoint Scanner
    private readonly Panel _scannerPage;
    private readonly ListView _scanList;
    private readonly ProgressBar _progressBar;
    private readonly Label _scanStatusLabel;
    private readonly ZenButton _btnQuickScan;
    private readonly ZenButton _btnFullScan;
    private readonly ZenButton _btnExport;

    private AsusAcpiProtocol? _acpi;
    private HardwareCapabilities? _caps;
    private Func<string>? _fanDiagBuilder;
    private IReadOnlyList<AcpiScanEntry> _lastEntries = [];
    private CancellationTokenSource? _scanCts;

    public event EventHandler? RestartAsAdminRequested;

    public DiagnosticsPanel()
    {
        UiFactory.ConfigureDpiTab(this);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.BgWindow
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Sub-tab strip
        _subTabs = new ZenTabBar
        {
            Dock = DockStyle.Top,
            UseWindowSurface = true,
            BackColor = Theme.BgWindow,
            Padding = new Padding(0, 0, 0, 12)
        };
        _subTabs.AddTab("caps", "Hardware Capabilities");
        _subTabs.AddTab("scanner", "ACPI Endpoint Scanner");
        _subTabs.TabSelected += (_, key) => SwitchSubTab(key);

        _subHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgWindow };

        // --- Sub-tab 1: Hardware Capabilities ---
        _capsPage = new RoundedCardPanel { Dock = DockStyle.Fill };
        var capLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Theme.BgCard
        };
        capLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        capLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        capLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        capLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        capLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        capLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        capLayout.Controls.Add(UiFactory.Heading("UX5406AA Hardware Identity & Multi-Backend Fan Matrix"), 0, 0);
        _identityLabel = UiFactory.Description("Detecting system model, processor, and BIOS...", ThemeRole.AccentCyan);
        capLayout.Controls.Add(_identityLabel, 0, 1);

        var capTools = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 0, 0, 8)
        };

        _btnCopyFanDiag = new ZenButton("Copy Fan Diagnostics", primary: true, () => Theme.AccentCyan)
        {
            Margin = new Padding(0, 0, 10, 6)
        };
        _btnCopyFanDiag.Click += (_, _) => CopyFanDiagnostics();

        _btnRestartAdmin = new ZenButton("Restart as Administrator", primary: false, () => Theme.AccentAmber)
        {
            Margin = new Padding(0, 0, 10, 6)
        };
        _btnRestartAdmin.Click += (_, _) => RestartAsAdminRequested?.Invoke(this, EventArgs.Empty);

        capTools.Controls.Add(_btnCopyFanDiag);
        capTools.Controls.Add(_btnRestartAdmin);
        capLayout.Controls.Add(capTools, 0, 2);

        _diagFeedbackLabel = UiFactory.Description("Tip: If Fan RPM shows -- on your 2026 UX5406AA, click 'Copy Fan Diagnostics' to inspect every ACPI fan register and HID device, or run HWiNFO64 (Shared Memory enabled) for automatic tachometer sync.");
        capLayout.Controls.Add(_diagFeedbackLabel, 0, 3);

        _capsList = new ListView
        {
            View = View.Details,
            FullRowSelect = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            BackColor = Theme.BgInput,
            ForeColor = Theme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.FontMono,
            Dock = DockStyle.Fill
        };
        _capsList.Columns.Add("Capability", 280);
        _capsList.Columns.Add("Endpoint / Driver", 190);
        _capsList.Columns.Add("Status / Raw Value", 420);
        capLayout.Controls.Add(_capsList, 0, 4);
        _capsPage.Controls.Add(capLayout);

        // --- Sub-tab 2: Endpoint Scanner ---
        _scannerPage = new RoundedCardPanel { Dock = DockStyle.Fill };
        var scanLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Theme.BgCard
        };
        scanLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        scanLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        scanLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        scanLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        scanLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        scanLayout.Controls.Add(UiFactory.Heading("Read-Only ATKACPI Endpoint Scanner (DSTS Probe)"), 0, 0);

        var scanToolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 6, 0, 10)
        };

        _btnQuickScan = new ZenButton("Quick Scan (Thermal / Fan / Power)", primary: true, () => Theme.AccentCyan) { Margin = new Padding(0, 0, 10, 8) };
        _btnFullScan = new ZenButton("Full Scan (0x0000..0x0016)") { Margin = new Padding(0, 0, 10, 8) };
        _btnExport = new ZenButton("Export Report", primary: false, () => Theme.AccentEmerald) { Enabled = false, Margin = new Padding(0, 0, 14, 8) };
        _progressBar = new ProgressBar
        {
            Size = new Size(180, 22),
            Margin = new Padding(0, 8, 0, 8),
            Style = ProgressBarStyle.Continuous
        };
        scanToolbar.Controls.AddRange([_btnQuickScan, _btnFullScan, _btnExport, _progressBar]);

        _scanStatusLabel = UiFactory.Description("Run a read-only DSTS probe to inspect every ACPI endpoint exposed by your UX5406AA BIOS.");

        _scanList = new ListView
        {
            View = View.Details,
            FullRowSelect = true,
            BackColor = Theme.BgInput,
            ForeColor = Theme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.FontMono,
            Dock = DockStyle.Fill
        };
        _scanList.Columns.Add("Endpoint", 120);
        _scanList.Columns.Add("Category", 110);
        _scanList.Columns.Add("Name", 290);
        _scanList.Columns.Add("Decoded Response", 320);

        _btnQuickScan.Click += async (_, _) => await RunScanAsync(fullRange: false);
        _btnFullScan.Click += async (_, _) => await RunScanAsync(fullRange: true);
        _btnExport.Click += (_, _) => ExportReport();

        scanLayout.Controls.Add(scanToolbar, 0, 1);
        scanLayout.Controls.Add(_scanStatusLabel, 0, 2);
        scanLayout.Controls.Add(_scanList, 0, 3);
        _scannerPage.Controls.Add(scanLayout);

        root.Controls.Add(_subTabs, 0, 0);
        root.Controls.Add(_subHost, 0, 1);
        Controls.Add(root);

        HandleCreated += (_, _) => ScaleListColumns();
        _subTabs.SelectTab("caps", raiseEvent: true);
    }

    private void ScaleListColumns()
    {
        if (_capsList.Columns.Count == 3)
        {
            _capsList.Columns[0].Width = Dpi.Scale(280, this);
            _capsList.Columns[1].Width = Dpi.Scale(190, this);
            _capsList.Columns[2].Width = Dpi.Scale(420, this);
        }
        if (_scanList.Columns.Count == 4)
        {
            _scanList.Columns[0].Width = Dpi.Scale(120, this);
            _scanList.Columns[1].Width = Dpi.Scale(110, this);
            _scanList.Columns[2].Width = Dpi.Scale(290, this);
            _scanList.Columns[3].Width = Dpi.Scale(320, this);
        }
        _progressBar.Size = new Size(Dpi.Scale(180, this), Dpi.Scale(22, this));
    }

    private void CopyFanDiagnostics()
    {
        if (_fanDiagBuilder is null) return;
        try
        {
            string report = _fanDiagBuilder();
            Clipboard.SetText(report);
            _diagFeedbackLabel.ForeColor = Theme.AccentEmerald;
            _diagFeedbackLabel.Text = "Copied Fan & ACPI Diagnostics report to clipboard! You can paste it anywhere to inspect exact raw hardware responses.";
        }
        catch (Exception ex)
        {
            _diagFeedbackLabel.ForeColor = Theme.AccentAmber;
            _diagFeedbackLabel.Text = $"Could not copy diagnostics: {ex.Message}";
        }
    }

    public void RefreshSubPagesTheme()
    {
        ThemeApplicator.ApplyRecursive(_capsPage);
        ThemeApplicator.ApplyRecursive(_scannerPage);
        foreach (ListViewItem item in _capsList.Items)
            item.ForeColor = item.Tag is bool ok && ok ? Theme.AccentEmerald : Theme.TextMuted;
        foreach (ListViewItem item in _scanList.Items)
            item.ForeColor = Theme.TextPrimary;
    }

    private void SwitchSubTab(string key)
    {
        _subHost.SuspendLayout();
        _subHost.Controls.Clear();
        _subHost.Controls.Add(key == "scanner" ? _scannerPage : _capsPage);
        _subHost.ResumeLayout();
    }

    public void Bind(AsusAcpiProtocol acpi, HardwareCapabilities caps, string winIoStatusNote, Func<string> fanDiagBuilder)
    {
        _acpi = acpi;
        _caps = caps;
        _fanDiagBuilder = fanDiagBuilder;

        string conn = caps.IsSimulated
            ? @"SIMULATED (\\.\ATKACPI not found)"
            : (caps.AcpiConnected ? @"CONNECTED (\\.\ATKACPI)" : "DISCONNECTED");

        _identityLabel.Text =
            $"Model: {caps.SystemModel}   |   CPU: {caps.ProcessorName}   |   BIOS: {caps.BiosVersion}\n" +
            $"ACPI: {conn}   |   Elevated: {(caps.IsAdministrator ? "Administrator" : "Standard User")}   |   Fan Source: {caps.FanSensorSource}";

        _btnRestartAdmin.Visible = !caps.IsAdministrator;

        _capsList.Items.Clear();
        AddCapRow("Thermal Mode Control", caps.ActiveModeEndpointName, caps.SupportsVivoThermalMode || caps.SupportsRogThermalMode);
        AddCapRow("Primary CPU Fan RPM (ATKACPI)", "0x00110013", caps.SupportsPrimaryFanRpm,
            caps.SupportsPrimaryFanRpm ? $"Supported (raw=0x{caps.RawAcpiFan1UInt:X8})" : $"Not reported (raw=0x{caps.RawAcpiFan1UInt:X8})");
        AddCapRow("Secondary Aux Fan RPM (ATKACPI)", "0x00110014", caps.SupportsSecondaryFanRpm,
            caps.SupportsSecondaryFanRpm ? $"Supported (raw=0x{caps.RawAcpiFan2UInt:X8})" : $"Not reported (raw=0x{caps.RawAcpiFan2UInt:X8})");
        AddCapRow("Mid Fan RPM (ATKACPI)", "0x00110031", caps.SupportsMidFanRpm,
            caps.SupportsMidFanRpm ? $"Supported (raw=0x{caps.RawAcpiMidFanUInt:X8})" : $"Not reported (raw=0x{caps.RawAcpiMidFanUInt:X8})");
        AddCapRow("ASUS EC Mailbox over HID", "VID 0B05 : PID 4543", caps.SupportsEcHid, caps.EcHidStatus);
        AddCapRow("ASUS System Analysis Driver", "AsusWinIO64.dll", caps.SupportsAsusWinIo, winIoStatusNote);
        AddCapRow("External Sensor Bridge", "HWiNFO SM2 / LHM / WMI", caps.ExternalSensorStatus.StartsWith("Active", StringComparison.OrdinalIgnoreCase), caps.ExternalSensorStatus);
        AddCapRow("Custom CPU Fan Curve (16B)", "0x00110024", caps.SupportsCustomCpuFanCurve);
        AddCapRow("Custom Aux Fan Curve (16B)", "0x00110025", caps.SupportsCustomAuxFanCurve);
        AddCapRow("2026 Fan Hysteresis", "0x00110034", caps.SupportsFanHysteresis);
        AddCapRow("ACPI CPU Temp Sensor", "0x00120094", caps.SupportsAcpiCpuTemp);
        AddCapRow("Battery Health Charge Cap", "0x00120057", caps.SupportsBatteryLimit);
        AddCapRow("ACPI Sustained Power (PL1 / SPL)", "0x001200A3", caps.SupportsAcpiPl1);
        AddCapRow("ACPI Short-Burst Power (PL2 / sPPT)", "0x001200A0", caps.SupportsAcpiPl2);
    }

    private void AddCapRow(string label, string endpoint, bool supported, string? customStatus = null)
    {
        var item = new ListViewItem(label);
        item.SubItems.Add(endpoint);
        item.SubItems.Add(customStatus ?? (supported ? "Supported" : "Not reported"));
        item.Tag = supported;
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
            if (_fanDiagBuilder is not null)
            {
                sb.AppendLine(_fanDiagBuilder());
                sb.AppendLine();
            }
            foreach (var e in _lastEntries)
            {
                sb.AppendLine($"0x{e.DeviceId:X8}  [{e.Category,-10}]  {e.KnownName,-38}  =>  {e.DecodedSummary}");
            }
            File.WriteAllText(dialog.FileName, sb.ToString());
        }

        _scanStatusLabel.Text = $"Exported diagnostic report to {dialog.FileName}";
    }
}
