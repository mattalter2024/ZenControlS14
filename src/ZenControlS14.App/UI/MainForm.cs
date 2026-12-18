using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;
using ZenControlS14.App.Native;
using ZenControlS14.App.UI.Panels;
using ZenControlS14.Core.Hardware;
using ZenControlS14.Core.Models;
using ZenControlS14.Core.Services;

namespace ZenControlS14.App.UI;

public sealed class MainForm : Form
{
    private readonly AsusAcpiProtocol _acpi;
    private readonly WindowsPowerService _powerService;
    private readonly TelemetryService _telemetryService;
    private readonly ConfigStore _configStore;
    private readonly ProfileOrchestrator _orchestrator;
    private readonly SmartFanController _smartFan = new();

    private AppConfig _config;
    private HardwareCapabilities _capabilities = new();

    // Navigation & Panels
    private readonly Panel _contentHost;
    private readonly Dictionary<string, Button> _navButtons = new();
    private readonly DashboardPanel _dashboardPanel = new();
    private readonly FanControlPanel _fanPanel = new();
    private readonly CpuControlPanel _cpuPanel = new();
    private readonly AutomationPanel _automationPanel = new();
    private readonly DiagnosticsPanel _diagnosticsPanel = new();
    private readonly Label _sidebarStatusLabel;

    // System Tray & Timer
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _trayHeaderItem;
    private readonly Dictionary<ThermalMode, ToolStripMenuItem> _trayModeItems = new();
    private readonly System.Windows.Forms.Timer _telemetryTimer;

    private bool _forceExit;
    private bool? _lastAcState;
    private bool _applyingProfile;

    public MainForm(bool startMinimizedArg)
    {
        Text = "ZenControl S14 — ASUS Zenbook S 14 (UX5406AA)";
        Size = new Size(1060, 740);
        MinimumSize = new Size(920, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.BgWindow;
        ForeColor = Theme.TextPrimary;
        Font = Theme.FontBody;
        Icon = Theme.CreateModeIcon(ThermalMode.Standard);

        // Initialize hardware transport (real \\.\ATKACPI on ASUS Windows, safe UX5406AA simulator otherwise)
        IAsusAcpiTransport transport = new Win32AtkAcpiTransport();
        if (!transport.IsConnected)
        {
            transport.Dispose();
            transport = new SimulatedAcpiTransport();
        }

        _acpi = new AsusAcpiProtocol(transport);
        _powerService = new WindowsPowerService();
        _telemetryService = new TelemetryService(_acpi, _powerService);
        _configStore = new ConfigStore();
        _config = _configStore.Load();
        _orchestrator = new ProfileOrchestrator(_acpi, _powerService);

        // Build Shell Layout (Left Sidebar + Content Host)
        var sidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 212,
            BackColor = Theme.BgSidebar,
            Padding = new Padding(12, 16, 12, 14)
        };

        var brandTitle = new Label
        {
            Text = "ZenControl S14",
            Font = Theme.FontBrand,
            ForeColor = Theme.TextPrimary,
            AutoSize = true,
            Location = new Point(14, 16)
        };

        var brandSub = new Label
        {
            Text = "UX5406AA · Panther Lake",
            Font = Theme.FontSmall,
            ForeColor = Theme.AccentCyan,
            AutoSize = true,
            Location = new Point(15, 42)
        };

        var navHost = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Location = new Point(10, 78),
            Size = new Size(192, 260),
            BackColor = Theme.BgSidebar
        };

        navHost.Controls.Add(CreateNavButton("dashboard", "  Dashboard"));
        navHost.Controls.Add(CreateNavButton("fans", "  Fan Curves & Hysteresis"));
        navHost.Controls.Add(CreateNavButton("cpu", "  CPU & Power Limits"));
        navHost.Controls.Add(CreateNavButton("automation", "  Automation & Tray"));
        navHost.Controls.Add(CreateNavButton("diagnostics", "  UX5406AA Diagnostics"));

        _sidebarStatusLabel = new Label
        {
            Text = "Initializing ATKACPI...",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextMuted,
            Dock = DockStyle.Bottom,
            Height = 52,
            Padding = new Padding(6, 4, 6, 4)
        };

        sidebar.Controls.AddRange([brandTitle, brandSub, navHost, _sidebarStatusLabel]);

        var divider = new Panel
        {
            Dock = DockStyle.Left,
            Width = 1,
            BackColor = Theme.Border
        };

        _contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.BgWindow
        };

        Controls.Add(_contentHost);
        Controls.Add(divider);
        Controls.Add(sidebar);

        // Wire panel events
        _dashboardPanel.ModeSelected += async (_, mode) => await SwitchModeAsync(mode, userInitiated: true);
        _dashboardPanel.BatteryLimitSelected += (_, pct) => ApplyBatteryLimit(pct);

        _fanPanel.FanProfileApplyRequested += async (_, fanProfile) =>
        {
            _config.FanProfiles[_config.ActiveMode] = fanProfile;
            _configStore.Save(_config);
            await SwitchModeAsync(_config.ActiveMode, userInitiated: true);
        };
        _fanPanel.ReadStockCurveRequested += (_, channel) =>
        {
            var stock = _acpi.GetStockFanCurve(channel, _config.ActiveMode);
            if (stock is not null)
            {
                _fanPanel.SetLoadedStockCurve(channel, stock);
                _dashboardPanel.SetStatusBanner($"Loaded stock BIOS curve for {channel} ({_config.ActiveMode}).", Theme.AccentCyan);
            }
            else
            {
                _dashboardPanel.SetStatusBanner("BIOS did not return a readable stock curve for this fan channel.", Theme.AccentAmber);
            }
        };
        _fanPanel.SmartFallbackChanged += (_, fallbackCfg) =>
        {
            _config.SmartFallback = fallbackCfg;
            _configStore.Save(_config);
            _smartFan.SyncExternalMode(_config.ActiveMode);
        };

        _cpuPanel.CpuSettingsApplyRequested += async (_, cpuSettings) =>
        {
            _config.CpuProfiles[_config.ActiveMode] = cpuSettings;
            _configStore.Save(_config);
            await SwitchModeAsync(_config.ActiveMode, userInitiated: true);
        };

        _automationPanel.SettingsChanged += (_, update) =>
        {
            _config.AutoSwitchOnPowerChange = update.AutoSwitchOnPowerChange;
            _config.AcPowerMode = update.AcMode;
            _config.BatteryPowerMode = update.BatteryMode;
            _config.StartWithWindows = update.StartWithWindows;
            _config.StartMinimizedToTray = update.StartMinimized;
            _config.MinimizeToTrayOnClose = update.MinimizeToTrayOnClose;
            _config.TelemetryIntervalMs = update.TelemetryIntervalMs;
            _configStore.Save(_config);

            if (_telemetryTimer is not null)
                _telemetryTimer.Interval = Math.Clamp(_config.TelemetryIntervalMs, 1000, 5000);
            _powerService.SetStartWithWindows(_config.StartWithWindows, Application.ExecutablePath);
        };

        // System Tray Context Menu
        var trayMenu = new ContextMenuStrip();
        _trayHeaderItem = new ToolStripMenuItem("ZenControl S14 — Initializing...") { Enabled = false };
        trayMenu.Items.Add(_trayHeaderItem);
        trayMenu.Items.Add(new ToolStripSeparator());

        foreach (var mode in new[] { ThermalMode.Whisper, ThermalMode.Standard, ThermalMode.Performance, ThermalMode.FullSpeed })
        {
            ThermalMode captured = mode;
            var item = new ToolStripMenuItem(Ux5406AaHardwareSpecs.Modes[mode].Name);
            item.Click += async (_, _) => await SwitchModeAsync(captured, userInitiated: true);
            _trayModeItems[mode] = item;
            trayMenu.Items.Add(item);
        }

        trayMenu.Items.Add(new ToolStripSeparator());
        var showItem = new ToolStripMenuItem("Open ZenControl S14");
        showItem.Click += (_, _) => RestoreFromTray();
        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) =>
        {
            _forceExit = true;
            Close();
        };
        trayMenu.Items.Add(showItem);
        trayMenu.Items.Add(exitItem);

        _trayIcon = new NotifyIcon
        {
            Icon = Theme.CreateModeIcon(_config.ActiveMode),
            Text = "ZenControl S14",
            ContextMenuStrip = trayMenu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

        // Telemetry polling timer
        _telemetryTimer = new System.Windows.Forms.Timer
        {
            Interval = Math.Clamp(_config.TelemetryIntervalMs, 1000, 5000)
        };
        _telemetryTimer.Tick += async (_, _) => await PollTelemetryAsync();

        // Listen for AC/Battery plug/unplug events
        SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;

        SelectTab("dashboard");

        Shown += async (_, _) =>
        {
            DarkTitleBar.Apply(Handle);
            await InitializeHardwareAsync();
            if (startMinimizedArg || _config.StartMinimizedToTray)
            {
                Hide();
            }
        };
    }

    private Button CreateNavButton(string key, string label)
    {
        var btn = new Button
        {
            Text = label,
            Width = 190,
            Height = 40,
            TextAlign = ContentAlignment.MiddleLeft,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.3f, FontStyle.Regular),
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgSidebar,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 0, 4)
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = Theme.BgCard;
        btn.Click += (_, _) => SelectTab(key);
        _navButtons[key] = btn;
        return btn;
    }

    private void SelectTab(string key)
    {
        foreach (var (k, btn) in _navButtons)
        {
            bool active = k == key;
            btn.BackColor = active ? Theme.BgCardHover : Theme.BgSidebar;
            btn.ForeColor = active ? Theme.TextPrimary : Theme.TextSecondary;
            btn.Font = new Font("Segoe UI", 9.3f, active ? FontStyle.Bold : FontStyle.Regular);
        }

        Control target = key switch
        {
            "fans" => _fanPanel,
            "cpu" => _cpuPanel,
            "automation" => _automationPanel,
            "diagnostics" => _diagnosticsPanel,
            _ => _dashboardPanel
        };

        _contentHost.SuspendLayout();
        _contentHost.Controls.Clear();
        _contentHost.Controls.Add(target);
        _contentHost.ResumeLayout();
    }

    private async Task InitializeHardwareAsync()
    {
        var identity = await Task.Run(TelemetryService.QuerySystemIdentity);
        _capabilities = await Task.Run(() => _acpi.ProbeCapabilities(identity.Model, identity.Processor, identity.BiosVersion));

        // Sync active mode from hardware if available
        var hwMode = _acpi.GetThermalMode();
        if (hwMode.HasValue)
            _config.ActiveMode = hwMode.Value;

        var hwBatLimit = _acpi.GetBatteryChargeLimit();
        if (hwBatLimit.HasValue)
            _config.BatteryChargeLimitPercent = hwBatLimit.Value;

        _smartFan.SyncExternalMode(_config.ActiveMode);

        // Bind all panels
        _diagnosticsPanel.Bind(_acpi, _capabilities);
        _automationPanel.LoadConfig(_config);
        _dashboardPanel.SetActiveMode(_config.ActiveMode);
        _dashboardPanel.SetBatteryLimit(_config.BatteryChargeLimitPercent, _capabilities.SupportsBatteryLimit);
        RefreshSubPanelsForActiveMode();
        UpdateTrayState();

        if (_capabilities.IsSimulated)
        {
            _sidebarStatusLabel.Text = "ATKACPI: Demo Mode\n(No ASUS driver found)";
            _sidebarStatusLabel.ForeColor = Theme.AccentAmber;
            _dashboardPanel.SetStatusBanner(
                @"\\.\ATKACPI not detected — running safe UX5406AA Simulation Mode. Install ASUS System Control Interface v3 on your Zenbook S 14 for live EC control.",
                Theme.AccentAmber);
        }
        else
        {
            _sidebarStatusLabel.Text = $"ATKACPI: Connected\n{_capabilities.ActiveModeEndpointName}";
            _sidebarStatusLabel.ForeColor = Theme.AccentEmerald;
            _dashboardPanel.SetStatusBanner(
                $"Connected to {_capabilities.SystemModel} ({_capabilities.ActiveModeEndpointName}) · BIOS {_capabilities.BiosVersion}",
                Theme.AccentEmerald);
        }

        await PollTelemetryAsync();
        _telemetryTimer.Start();
    }

    private void RefreshSubPanelsForActiveMode()
    {
        var floor = _acpi.GetFanFloor(FanChannel.PrimaryCpu);
        _fanPanel.LoadState(
            _config.ActiveMode,
            _config.GetFanProfile(_config.ActiveMode),
            _config.SmartFallback,
            _capabilities,
            floor);
        _cpuPanel.LoadState(
            _config.ActiveMode,
            _config.GetCpuProfile(_config.ActiveMode),
            _capabilities);
    }

    private async Task SwitchModeAsync(ThermalMode mode, bool userInitiated)
    {
        if (_applyingProfile) return;
        _applyingProfile = true;

        try
        {
            _config.ActiveMode = mode;
            if (userInitiated)
                _smartFan.SyncExternalMode(mode);

            _dashboardPanel.SetActiveMode(mode);
            RefreshSubPanelsForActiveMode();
            UpdateTrayState();

            var result = await _orchestrator.ApplyProfileAsync(mode, _config, _capabilities);
            _configStore.Save(_config);

            string summary = $"{Ux5406AaHardwareSpecs.Modes[mode].Name} applied" +
                             (result.FanCurvesApplied ? (result.FanCurvesUsedRangeFallback ? " · Fan range set" : " · Custom curves active") : "") +
                             (result.HysteresisApplied ? " · Hysteresis set" : "") +
                             (result.PowerLimitsApplied ? " · ACPI PL1/PL2 set" : "");

            _dashboardPanel.SetStatusBanner(summary, result.ModeWriteOk ? Theme.AccentForMode(mode) : Theme.AccentAmber);
        }
        finally
        {
            _applyingProfile = false;
        }
    }

    private void ApplyBatteryLimit(int percent)
    {
        bool ok = _acpi.SetBatteryChargeLimit(percent);
        if (ok)
        {
            _config.BatteryChargeLimitPercent = percent;
            _configStore.Save(_config);
            _dashboardPanel.SetBatteryLimit(percent, _capabilities.SupportsBatteryLimit);
            _dashboardPanel.SetStatusBanner($"Battery charge limit set to {percent}% (ASUS 0x00120057).", Theme.AccentEmerald);
        }
        else
        {
            _dashboardPanel.SetStatusBanner($"BIOS ignored battery charge cap write ({percent}%).", Theme.AccentAmber);
        }
    }

    private async Task PollTelemetryAsync()
    {
        var snap = await Task.Run(() => _telemetryService.Capture());

        _dashboardPanel.UpdateTelemetry(snap);
        _fanPanel.UpdateLiveTemperature(snap.CpuTempC);

        // Update tray tooltip (63-char Win32 limit)
        string t = snap.CpuTempC.HasValue ? $"{snap.CpuTempC:F0}°C" : "--°C";
        string f = snap.PrimaryFanRpm.HasValue ? $"{snap.PrimaryFanRpm}RPM" : "--";
        string modeName = Ux5406AaHardwareSpecs.Modes[_config.ActiveMode].Name;
        string tip = $"ZenControl S14 | {modeName} | {t} | {f}";
        _trayIcon.Text = tip.Length > 63 ? tip[..63] : tip;
        _trayHeaderItem.Text = $"{modeName} · CPU {t} · Fan {f}";

        // Detect AC/DC transition on first sample or change
        if (_lastAcState.HasValue && _lastAcState.Value != snap.OnAcPower && _config.AutoSwitchOnPowerChange)
        {
            ThermalMode target = snap.OnAcPower ? _config.AcPowerMode : _config.BatteryPowerMode;
            if (target != _config.ActiveMode)
                await SwitchModeAsync(target, userInitiated: false);
        }
        _lastAcState = snap.OnAcPower;

        // Evaluate optional Smart Thermal-Mode Auto-Governor fallback
        if (_config.SmartFallback.Enabled && snap.CpuTempC.HasValue && !_applyingProfile)
        {
            var suggested = _smartFan.Evaluate(snap.CpuTempC.Value, _config.SmartFallback);
            if (suggested.HasValue && suggested.Value != _config.ActiveMode)
            {
                await SwitchModeAsync(suggested.Value, userInitiated: false);
            }
        }
    }

    private void OnSystemPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.StatusChange && _config.AutoSwitchOnPowerChange && !IsDisposed)
        {
            BeginInvoke(async () => await PollTelemetryAsync());
        }
        else if (e.Mode == PowerModes.Resume && !IsDisposed)
        {
            // Re-apply active mode after Modern Standby / S0ix resume
            BeginInvoke(async () => await SwitchModeAsync(_config.ActiveMode, userInitiated: false));
        }
    }

    private void UpdateTrayState()
    {
        foreach (var (m, item) in _trayModeItems)
            item.Checked = m == _config.ActiveMode;

        var oldIcon = _trayIcon.Icon;
        _trayIcon.Icon = Theme.CreateModeIcon(_config.ActiveMode);
        oldIcon?.Dispose();

        var oldFormIcon = Icon;
        Icon = Theme.CreateModeIcon(_config.ActiveMode);
        oldFormIcon?.Dispose();
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_forceExit && _config.MinimizeToTrayOnClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        _telemetryTimer.Stop();
        SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _telemetryService.Dispose();
        _acpi.Dispose();
        base.OnFormClosing(e);
    }
}
