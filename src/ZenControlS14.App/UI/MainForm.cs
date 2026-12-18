using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;
using ZenControlS14.App.Native;
using ZenControlS14.App.UI.Controls;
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

    // Top-Tabbed Shell & Dedicated Section Panels
    private readonly ZenTabBar _tabBar;
    private readonly Panel _contentHost;
    private readonly Label _headerModeBadge;
    private readonly Label _headerAcpiStatus;
    private readonly ZenButton _btnThemeToggle;

    private readonly DashboardPanel _dashboardPanel;
    private readonly LiveMonitorPanel _monitorPanel;
    private readonly FanCurvePanel _fanCurvePanel;
    private readonly FanTuningPanel _fanTuningPanel;
    private readonly CpuControlPanel _cpuPanel;
    private readonly PowerLimitsPanel _powerLimitsPanel;
    private readonly AutomationPanel _automationPanel;
    private readonly DiagnosticsPanel _diagnosticsPanel;

    // System Tray & Polling Timer
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _trayHeaderItem;
    private readonly Dictionary<ThermalMode, ToolStripMenuItem> _trayModeItems = new();
    private readonly Dictionary<string, ToolStripMenuItem> _trayWinPowerItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Windows.Forms.Timer _telemetryTimer;

    private bool _forceExit;
    private bool? _lastAcState;
    private bool _applyingProfile;

    public MainForm(bool startMinimizedArg)
    {
        // Load config and initialize Light / Dark theme BEFORE building UI controls
        _configStore = new ConfigStore();
        _config = _configStore.Load();
        Theme.SetDarkMode(ResolveIsDark(_config.ThemeMode));

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "ZenControl S14 — ASUS Zenbook S 14 (UX5406AA)";
        var workArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1440, 900);
        int initW = Math.Min(1140, Math.Max(880, (int)(workArea.Width * 0.88)));
        int initH = Math.Min(800, Math.Max(620, (int)(workArea.Height * 0.88)));
        ClientSize = new Size(initW, initH);
        MinimumSize = new Size(860, 580);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.BgWindow;
        ForeColor = Theme.TextPrimary;
        Font = Theme.FontBody;
        Icon = Theme.CreateModeIcon(_config.ActiveMode);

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
        _orchestrator = new ProfileOrchestrator(_acpi, _powerService);

        // Instantiate all 8 tab panels using the active theme
        _dashboardPanel = new DashboardPanel();
        _monitorPanel = new LiveMonitorPanel();
        _fanCurvePanel = new FanCurvePanel();
        _fanTuningPanel = new FanTuningPanel();
        _cpuPanel = new CpuControlPanel();
        _powerLimitsPanel = new PowerLimitsPanel();
        _automationPanel = new AutomationPanel();
        _diagnosticsPanel = new DiagnosticsPanel();

        // --- Spacious Top Header Bar ---
        var headerBar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.BgSidebar,
            Tag = ThemeRole.SidebarSurface,
            Padding = new Padding(24, 14, 24, 10)
        };
        headerBar.HandleCreated += (_, _) => headerBar.Padding = Dpi.Pad(24, 14, 24, 10, headerBar);
        headerBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        headerBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var brandFlow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Theme.BgSidebar,
            Tag = ThemeRole.SidebarSurface,
            Margin = new Padding(0)
        };

        var brandTitle = new Label
        {
            Text = "ZenControl S14",
            Font = Theme.FontBrand,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgSidebar,
            Tag = ThemeRole.TextPrimary,
            AutoSize = true,
            Margin = new Padding(0, 2, 12, 0)
        };

        var brandSub = new Label
        {
            Text = "UX5406AA",
            Font = Theme.FontSmall,
            ForeColor = Theme.AccentCyan,
            BackColor = Theme.BgSidebar,
            Tag = ThemeRole.AccentCyan,
            AutoSize = true,
            Margin = new Padding(0, 7, 0, 0)
        };

        brandFlow.Controls.Add(brandTitle);
        brandFlow.Controls.Add(brandSub);

        var rightStatusFlow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Theme.BgSidebar,
            Tag = ThemeRole.SidebarSurface,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0)
        };

        _headerModeBadge = new Label
        {
            Text = "Standard",
            Font = Theme.FontButtonBold,
            ForeColor = Theme.AccentCyan,
            BackColor = Theme.BgCard,
            Padding = new Padding(12, 6, 12, 6),
            AutoSize = true,
            Margin = new Padding(0, 3, 14, 0)
        };

        _headerAcpiStatus = new Label
        {
            Text = "Connecting...",
            Font = Theme.FontSmall,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgSidebar,
            AutoSize = true,
            Margin = new Padding(0, 9, 14, 0)
        };

        _btnThemeToggle = new ZenButton(Theme.IsDark ? "Light Mode" : "Dark Mode", primary: false)
        {
            Margin = new Padding(0)
        };
        _btnThemeToggle.Click += (_, _) =>
        {
            AppThemeMode next = Theme.IsDark ? AppThemeMode.Light : AppThemeMode.Dark;
            ApplyThemeMode(next, persist: true);
        };

        rightStatusFlow.Controls.Add(_headerModeBadge);
        rightStatusFlow.Controls.Add(_headerAcpiStatus);
        rightStatusFlow.Controls.Add(_btnThemeToggle);

        headerBar.Controls.Add(brandFlow, 0, 0);
        headerBar.Controls.Add(new Panel { Height = 1, BackColor = Theme.BgSidebar, Tag = ThemeRole.SidebarSurface }, 1, 0);
        headerBar.Controls.Add(rightStatusFlow, 2, 0);

        // --- Single-Row Horizontal Section Tab Bar ---
        _tabBar = new ZenTabBar { Dock = DockStyle.Top };
        _tabBar.AddTab("overview", "Overview");
        _tabBar.AddTab("monitor", "Monitor");
        _tabBar.AddTab("curves", "Fan Curves");
        _tabBar.AddTab("fantuning", "Fan Tuning");
        _tabBar.AddTab("cpu", "CPU");
        _tabBar.AddTab("power", "Power");
        _tabBar.AddTab("automation", "Automation");
        _tabBar.AddTab("diagnostics", "Diagnostics");
        _tabBar.TabSelected += (_, key) => ShowTabPanel(key);

        var tabBorder = new Panel
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = Theme.Border,
            Tag = ThemeRole.BorderDivider
        };

        _contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.BgWindow,
            Tag = ThemeRole.WindowSurface
        };

        Controls.Add(_contentHost);
        Controls.Add(tabBorder);
        Controls.Add(_tabBar);
        Controls.Add(headerBar);

        // --- Wire Panel Events ---
        _dashboardPanel.ModeSelected += async (_, mode) => await SwitchModeAsync(mode, userInitiated: true);
        _dashboardPanel.WindowsPowerModeSelected += (_, overlayGuid) => ApplyWindowsPowerMode(overlayGuid);
        _dashboardPanel.WindowsPowerPlanSelected += (_, planGuid) => ApplyWindowsPowerPlan(planGuid);
        _dashboardPanel.BatteryLimitSelected += (_, pct) => ApplyBatteryLimit(pct);
        _dashboardPanel.OpenDiagnosticsRequested += (_, _) => _tabBar.SelectTab("diagnostics", raiseEvent: true);
        _dashboardPanel.ApplyCoolBatteryPresetRequested += async (_, _) => await ApplyCoolBatteryPresetAsync();
        _dashboardPanel.ArmAutoWhisperRequested += (_, _) => ArmAutoWhisperOnUnplug();
        _dashboardPanel.RestoreWhisperDefaultsRequested += async (_, _) => await RestoreStockWhisperAsync();

        _fanCurvePanel.FanCurvesApplyRequested += async (_, fanProfile) =>
        {
            var existing = _config.GetFanProfile(_config.ActiveMode);
            existing.ApplyCustomCurves = fanProfile.ApplyCustomCurves;
            existing.LinkDualFans = fanProfile.LinkDualFans;
            existing.PrimaryFanCurve = fanProfile.PrimaryFanCurve.Clone();
            existing.SecondaryFanCurve = fanProfile.SecondaryFanCurve.Clone();
            _configStore.Save(_config);
            await SwitchModeAsync(_config.ActiveMode, userInitiated: true);
        };

        _fanCurvePanel.ReadStockCurveRequested += (_, channel) =>
        {
            var stock = _acpi.GetStockFanCurve(channel, _config.ActiveMode);
            if (stock is not null)
            {
                _fanCurvePanel.SetLoadedStockCurve(channel, stock);
                _dashboardPanel.SetStatusBanner($"Loaded stock BIOS curve for {channel} ({_config.ActiveMode}).", Theme.AccentCyan);
            }
            else
            {
                _dashboardPanel.SetStatusBanner("BIOS did not return a readable stock curve for this fan channel.", Theme.AccentAmber);
            }
        };

        _fanTuningPanel.HysteresisApplyRequested += async (_, fanProfile) =>
        {
            var existing = _config.GetFanProfile(_config.ActiveMode);
            existing.ApplyHysteresis = fanProfile.ApplyHysteresis;
            existing.HysteresisUp = fanProfile.HysteresisUp;
            existing.HysteresisDown = fanProfile.HysteresisDown;
            _configStore.Save(_config);
            await SwitchModeAsync(_config.ActiveMode, userInitiated: true);
        };

        _fanTuningPanel.SmartFallbackChanged += (_, fallbackCfg) =>
        {
            _config.SmartFallback = fallbackCfg;
            _configStore.Save(_config);
            _smartFan.SyncExternalMode(_config.ActiveMode);
        };

        _cpuPanel.CpuSettingsApplyRequested += async (_, cpuSettings) =>
        {
            var existing = _config.GetCpuProfile(_config.ActiveMode);
            cpuSettings.ApplyAcpiPowerLimits = existing.ApplyAcpiPowerLimits;
            cpuSettings.Pl1SustainedWatts = existing.Pl1SustainedWatts;
            cpuSettings.Pl2ShortBurstWatts = existing.Pl2ShortBurstWatts;
            _config.CpuProfiles[_config.ActiveMode] = cpuSettings;
            _configStore.Save(_config);
            await SwitchModeAsync(_config.ActiveMode, userInitiated: true);
        };

        _powerLimitsPanel.WindowsPowerModeSelected += (_, overlayGuid) => ApplyWindowsPowerMode(overlayGuid);
        _powerLimitsPanel.WindowsPowerPlanSelected += (_, planGuid) => ApplyWindowsPowerPlan(planGuid);
        _powerLimitsPanel.PowerLimitsApplyRequested += async (_, powerSettings) =>
        {
            var existing = _config.GetCpuProfile(_config.ActiveMode);
            existing.ApplyAcpiPowerLimits = powerSettings.ApplyAcpiPowerLimits;
            existing.Pl1SustainedWatts = powerSettings.Pl1SustainedWatts;
            existing.Pl2ShortBurstWatts = powerSettings.Pl2ShortBurstWatts;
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

            bool themeChanged = _config.ThemeMode != update.ThemeMode;
            _config.ThemeMode = update.ThemeMode;
            _configStore.Save(_config);

            if (themeChanged)
                ApplyThemeMode(update.ThemeMode, persist: false);

            if (_telemetryTimer is not null)
                _telemetryTimer.Interval = Math.Clamp(_config.TelemetryIntervalMs, 1000, 5000);
            _powerService.SetStartWithWindows(_config.StartWithWindows, Application.ExecutablePath);
        };

        // --- System Tray Context Menu ---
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
        var winPowerSubmenu = new ToolStripMenuItem("Windows Power Mode");
        foreach (var (label, guid) in new[]
                 {
                     ("Best Power Efficiency", Ux5406AaHardwareSpecs.WinPowerModeEfficiency),
                     ("Balanced", Ux5406AaHardwareSpecs.WinPowerModeBalanced),
                     ("Best Performance", Ux5406AaHardwareSpecs.WinPowerModePerformance)
                 })
        {
            string capturedGuid = guid;
            var pItem = new ToolStripMenuItem(label);
            pItem.Click += (_, _) => ApplyWindowsPowerMode(capturedGuid);
            _trayWinPowerItems[guid] = pItem;
            winPowerSubmenu.DropDownItems.Add(pItem);
        }
        trayMenu.Items.Add(winPowerSubmenu);

        trayMenu.Items.Add(new ToolStripSeparator());
        var toggleThemeTray = new ToolStripMenuItem("Toggle Light / Dark Theme");
        toggleThemeTray.Click += (_, _) => ApplyThemeMode(Theme.IsDark ? AppThemeMode.Light : AppThemeMode.Dark, persist: true);
        var showItem = new ToolStripMenuItem("Open ZenControl S14");
        showItem.Click += (_, _) => RestoreFromTray();
        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) =>
        {
            _forceExit = true;
            Close();
        };
        trayMenu.Items.Add(toggleThemeTray);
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

        SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;

        _tabBar.SelectTab("overview", raiseEvent: true);

        Shown += async (_, _) =>
        {
            DarkTitleBar.Apply(Handle, Theme.IsDark);
            FitWindowToScreen();
            await InitializeHardwareAsync();
            if (startMinimizedArg || _config.StartMinimizedToTray)
            {
                Hide();
            }
        };
    }

    private void FitWindowToScreen()
    {
        try
        {
            var area = Screen.FromControl(this).WorkingArea;
            int maxW = Math.Max(MinimumSize.Width, (int)(area.Width * 0.92));
            int maxH = Math.Max(MinimumSize.Height, (int)(area.Height * 0.92));
            if (Width > maxW || Height > maxH)
            {
                Size = new Size(Math.Min(Width, maxW), Math.Min(Height, maxH));
                CenterToScreen();
            }
        }
        catch { }
    }

    private static bool ResolveIsDark(AppThemeMode mode) => mode switch
    {
        AppThemeMode.Dark => true,
        AppThemeMode.Light => false,
        AppThemeMode.System => DarkTitleBar.IsWindowsDarkMode(),
        _ => false
    };

    private void ApplyThemeMode(AppThemeMode mode, bool persist)
    {
        if (persist)
        {
            _config.ThemeMode = mode;
            _configStore.Save(_config);
            _automationPanel.LoadConfig(_config);
        }

        Theme.SetDarkMode(ResolveIsDark(mode));
        DarkTitleBar.Apply(Handle, Theme.IsDark);

        SuspendLayout();
        BackColor = Theme.BgWindow;
        ForeColor = Theme.TextPrimary;

        ThemeApplicator.ApplyRecursive(this);
        foreach (Control panel in new Control[]
                 {
                     _dashboardPanel, _monitorPanel, _fanCurvePanel, _fanTuningPanel,
                     _cpuPanel, _powerLimitsPanel, _automationPanel, _diagnosticsPanel
                 })
        {
            panel.BackColor = Theme.BgWindow;
            ThemeApplicator.ApplyRecursive(panel);
        }
        _diagnosticsPanel.RefreshSubPagesTheme();

        _btnThemeToggle.Text = Theme.IsDark ? "Light Mode" : "Dark Mode";
        _headerModeBadge.BackColor = Theme.BgCard;
        _headerAcpiStatus.BackColor = Theme.BgSidebar;
        _headerAcpiStatus.ForeColor = _capabilities.IsSimulated ? Theme.AccentAmber : Theme.AccentEmerald;
        _dashboardPanel.SetBatteryLimit(_config.BatteryChargeLimitPercent, _capabilities.SupportsBatteryLimit);
        UpdateModeAndTrayChrome();

        ResumeLayout(performLayout: true);
        Refresh();
    }

    private void ShowTabPanel(string key)
    {
        Control target = key switch
        {
            "monitor" => _monitorPanel,
            "curves" => _fanCurvePanel,
            "fantuning" => _fanTuningPanel,
            "cpu" => _cpuPanel,
            "power" => _powerLimitsPanel,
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
        _diagnosticsPanel.RestartAsAdminRequested += (_, _) =>
        {
            if (AsusWinIoFanProvider.RestartAsAdministrator(Application.ExecutablePath))
            {
                _forceExit = true;
                Close();
            }
        };

        await Task.Run(() => _telemetryService.InitializeProviders());
        var identity = await Task.Run(TelemetryService.QuerySystemIdentity);
        _capabilities = await Task.Run(() => _acpi.ProbeCapabilities(identity.Model, identity.Processor, identity.BiosVersion));

        // Capture one initial telemetry sample to resolve multi-source fan RPM provider
        var firstSnap = await Task.Run(() => _telemetryService.Capture());
        _capabilities.IsAdministrator = AsusWinIoFanProvider.IsRunningAsAdministrator();
        _capabilities.SupportsEcHid = _telemetryService.EcHidFans.IsReady;
        _capabilities.EcHidStatus = _telemetryService.EcHidFans.StatusNote;
        _capabilities.SupportsAsusWinIo = _telemetryService.WinIoFans.IsWinIoReady;
        _capabilities.AsusWinIoPath = _telemetryService.WinIoFans.DiscoveredDllPath;
        _capabilities.AsusWinIoVersion = _telemetryService.WinIoFans.DiscoveredDllVersion;
        _capabilities.AsusWinIoFanCount = _telemetryService.WinIoFans.DetectedFanCount;
        _capabilities.ExternalSensorStatus = _telemetryService.ExternalFans.StatusNote;
        _capabilities.FanSensorSource = firstSnap.FanSensorSource ?? _telemetryService.LastFanSensorSource;
        _capabilities.RawAcpiFan1 = _acpi.GetFanRpmRaw(FanChannel.PrimaryCpu);
        _capabilities.RawAcpiFan2 = _acpi.GetFanRpmRaw(FanChannel.SecondaryAux);

        var hwMode = _acpi.GetThermalMode();
        if (hwMode.HasValue)
            _config.ActiveMode = hwMode.Value;

        var hwBatLimit = _acpi.GetBatteryChargeLimit();
        if (hwBatLimit.HasValue)
            _config.BatteryChargeLimitPercent = hwBatLimit.Value;

        _smartFan.SyncExternalMode(_config.ActiveMode);

        _diagnosticsPanel.Bind(
            _acpi,
            _capabilities,
            _telemetryService.WinIoFans.StatusNote,
            () => _telemetryService.BuildFanDiagnosticsReport(_capabilities));
        _automationPanel.LoadConfig(_config);
        _dashboardPanel.SetActiveMode(_config.ActiveMode);
        _dashboardPanel.SetBatteryLimit(_config.BatteryChargeLimitPercent, _capabilities.SupportsBatteryLimit);
        RefreshSubPanelsForActiveMode();
        RefreshWindowsPowerUi();
        UpdateModeAndTrayChrome();

        if (_capabilities.IsSimulated)
        {
            _headerAcpiStatus.Text = "ATKACPI: Demo Mode";
            _headerAcpiStatus.ForeColor = Theme.AccentAmber;
            _dashboardPanel.SetStatusBanner(
                @"\\.\ATKACPI not detected — running safe UX5406AA Simulation Mode. Install ASUS System Control Interface v3 on your Zenbook S 14 for live EC control.",
                Theme.AccentAmber);
        }
        else
        {
            _headerAcpiStatus.Text = "ATKACPI: Connected";
            _headerAcpiStatus.ForeColor = Theme.AccentEmerald;

            bool fansMissing = _capabilities.FanSensorSource == "Unavailable";
            string fanNote = fansMissing
                ? " · Fan RPM not exposed on ATKACPI (click Fan Diagnostics to copy probe report or enable HWiNFO64 Shared Memory)"
                : $" · Fans: {_capabilities.FanSensorSource}";

            _dashboardPanel.SetStatusBanner(
                $"Connected to {_capabilities.SystemModel} ({_capabilities.ActiveModeEndpointName}) · BIOS {_capabilities.BiosVersion}{fanNote}",
                fansMissing ? Theme.AccentAmber : Theme.AccentEmerald,
                showFanDiagnosticsButton: fansMissing);
        }

        await PollTelemetryAsync();
        _telemetryTimer.Start();
    }

    private string? _lastSyncedOverlayGuid;
    private Guid? _lastSyncedPlanGuid;

    private void RefreshWindowsPowerUi(string? expectedOverlayOverride = null)
    {
        string activeOverlay = expectedOverlayOverride ?? _powerService.GetActivePowerModeGuid();
        string label = WindowsPowerService.FormatPowerModeLabel(activeOverlay);
        var plans = _powerService.GetAvailablePowerPlans();
        Guid activePlanGuid = plans.FirstOrDefault(p => p.IsActive)?.Guid ?? Guid.Empty;

        _lastSyncedOverlayGuid = activeOverlay;
        _lastSyncedPlanGuid = activePlanGuid;

        _dashboardPanel.UpdateWindowsPowerState(activeOverlay, plans, label);
        _powerLimitsPanel.UpdateWindowsPowerState(activeOverlay, plans, label);

        foreach (var (guid, item) in _trayWinPowerItems)
            item.Checked = guid.Equals(activeOverlay, StringComparison.OrdinalIgnoreCase);

        UpdateHeaderModeBadge(label);
    }

    private void ApplyWindowsPowerMode(string overlayGuid)
    {
        var (ok, detail) = _powerService.SetWindowsPowerModeOverlay(overlayGuid);
        if (ok)
        {
            var cpuProfile = _config.GetCpuProfile(_config.ActiveMode);
            cpuProfile.WindowsPowerModeGuid = overlayGuid;
            _configStore.Save(_config);
            _cpuPanel.LoadState(_config.ActiveMode, cpuProfile);
        }

        // Reflect immediately, then verify from Windows after a brief 150ms settle
        RefreshWindowsPowerUi(ok ? overlayGuid : null);
        _dashboardPanel.SetStatusBanner(detail, ok ? Theme.AccentCyan : Theme.AccentAmber,
            showFanDiagnosticsButton: _capabilities.FanSensorSource == "Unavailable" && !_capabilities.IsSimulated);

        _ = Task.Run(async () =>
        {
            await Task.Delay(150);
            if (!IsDisposed && IsHandleCreated)
                BeginInvoke(async () =>
                {
                    RefreshWindowsPowerUi();
                    await PollTelemetryAsync();
                });
        });
    }

    private void ApplyWindowsPowerPlan(Guid schemeGuid)
    {
        var (ok, detail) = _powerService.SetActivePowerPlan(schemeGuid);
        RefreshWindowsPowerUi();
        _dashboardPanel.SetStatusBanner(detail, ok ? Theme.AccentCyan : Theme.AccentAmber,
            showFanDiagnosticsButton: _capabilities.FanSensorSource == "Unavailable" && !_capabilities.IsSimulated);
        _ = PollTelemetryAsync();
    }

    private void RefreshSubPanelsForActiveMode()
    {
        var fanProfile = _config.GetFanProfile(_config.ActiveMode);
        var cpuProfile = _config.GetCpuProfile(_config.ActiveMode);
        var floor = _acpi.GetFanFloor(FanChannel.PrimaryCpu);

        _fanCurvePanel.LoadState(_config.ActiveMode, fanProfile, _capabilities, floor);
        _fanTuningPanel.LoadState(fanProfile, _config.SmartFallback, _capabilities);
        _cpuPanel.LoadState(_config.ActiveMode, cpuProfile);
        _powerLimitsPanel.LoadState(_config.ActiveMode, cpuProfile, _capabilities);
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
            UpdateModeAndTrayChrome();

            var result = await _orchestrator.ApplyProfileAsync(mode, _config, _capabilities);
            _configStore.Save(_config);
            RefreshWindowsPowerUi();

            string summary = $"{Ux5406AaHardwareSpecs.Modes[mode].Name} applied" +
                             (result.FanCurvesApplied ? (result.FanCurvesUsedRangeFallback ? " · Fan range set" : " · Custom curves active") : "") +
                             (result.HysteresisApplied ? " · Hysteresis set" : "") +
                             (result.PowerLimitsApplied ? " · ACPI PL1/PL2 set" : "");

            _dashboardPanel.SetStatusBanner(
                summary,
                result.ModeWriteOk ? Theme.AccentForMode(mode) : Theme.AccentAmber,
                showFanDiagnosticsButton: _capabilities.FanSensorSource == "Unavailable" && !_capabilities.IsSimulated);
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

    private async Task ApplyCoolBatteryPresetAsync()
    {
        var existingWhisper = _config.GetCpuProfile(ThermalMode.Whisper);
        _config.CpuProfiles[ThermalMode.Whisper] = BatteryCoolingAdvisor.CreateCoolBatteryCpuPreset(existingWhisper);
        _config.AutoSwitchOnPowerChange = true;
        _config.BatteryPowerMode = ThermalMode.Whisper;
        _configStore.Save(_config);
        _automationPanel.LoadConfig(_config);

        bool unplugged = _lastAcState == false;
        if (unplugged || _config.ActiveMode == ThermalMode.Whisper)
        {
            await SwitchModeAsync(ThermalMode.Whisper, userInitiated: true);
            _dashboardPanel.SetStatusBanner(
                "Cool Battery Mode applied: Whisper + Best Power Efficiency + Boost Disabled + EPP 85 + 2.8 GHz cap + Auto-Whisper armed.",
                Theme.AccentEmerald,
                showFanDiagnosticsButton: _capabilities.FanSensorSource == "Unavailable" && !_capabilities.IsSimulated);
        }
        else
        {
            RefreshSubPanelsForActiveMode();
            _dashboardPanel.SetStatusBanner(
                "Whisper profile pre-tuned for cool battery use (Boost Disabled, EPP 85, 2.8 GHz cap) & Auto-Whisper armed for when you unplug.",
                Theme.AccentEmerald,
                showFanDiagnosticsButton: _capabilities.FanSensorSource == "Unavailable" && !_capabilities.IsSimulated);
        }

        await PollTelemetryAsync();
    }

    private void ArmAutoWhisperOnUnplug()
    {
        _config.AutoSwitchOnPowerChange = true;
        _config.BatteryPowerMode = ThermalMode.Whisper;
        _configStore.Save(_config);
        _automationPanel.LoadConfig(_config);
        _dashboardPanel.SetStatusBanner(
            "Auto-Whisper armed: ZenControl S14 will automatically switch to Whisper mode whenever you unplug.",
            Theme.AccentCyan,
            showFanDiagnosticsButton: _capabilities.FanSensorSource == "Unavailable" && !_capabilities.IsSimulated);
        _ = PollTelemetryAsync();
    }

    private async Task RestoreStockWhisperAsync()
    {
        _config.CpuProfiles[ThermalMode.Whisper] = CpuSettings.CreateDefaultFor(ThermalMode.Whisper);
        _configStore.Save(_config);
        RefreshSubPanelsForActiveMode();
        if (_config.ActiveMode == ThermalMode.Whisper)
            await SwitchModeAsync(ThermalMode.Whisper, userInitiated: true);
        _dashboardPanel.SetStatusBanner(
            "Restored Whisper profile to stock ZenControl S14 defaults.",
            Theme.AccentCyan,
            showFanDiagnosticsButton: _capabilities.FanSensorSource == "Unavailable" && !_capabilities.IsSimulated);
        await PollTelemetryAsync();
    }

    private async Task PollTelemetryAsync()
    {
        var snap = await Task.Run(() => _telemetryService.Capture());

        // Live two-way sync: detect Windows Power Mode / Plan changes made outside the app (Windows Settings, Taskbar, etc.)
        if (!_applyingProfile)
        {
            string liveOverlay = _powerService.GetActivePowerModeGuid();
            Guid livePlan = _powerService.GetActivePowerPlan().Guid;
            if (!string.Equals(liveOverlay, _lastSyncedOverlayGuid, StringComparison.OrdinalIgnoreCase) ||
                livePlan != _lastSyncedPlanGuid)
            {
                RefreshWindowsPowerUi(liveOverlay);
            }

            // Detect external ASUS firmware thermal mode switches (e.g. Fn+F shortcut or MyASUS)
            if (!_acpi.IsSimulated)
            {
                var hwMode = await Task.Run(() => _acpi.GetThermalMode());
                if (hwMode.HasValue && hwMode.Value != _config.ActiveMode)
                {
                    _config.ActiveMode = hwMode.Value;
                    _smartFan.SyncExternalMode(hwMode.Value);
                    _dashboardPanel.SetActiveMode(hwMode.Value);
                    RefreshSubPanelsForActiveMode();
                    UpdateModeAndTrayChrome();
                }
            }
        }

        _dashboardPanel.UpdateTelemetry(snap);
        _dashboardPanel.UpdateCoolingAdvice(BatteryCoolingAdvisor.Evaluate(snap, _config));
        _monitorPanel.UpdateTelemetry(snap);
        _fanCurvePanel.UpdateLiveTemperature(snap.CpuTempC);

        string t = snap.CpuTempC.HasValue ? $"{snap.CpuTempC:F0}°C" : "--°C";
        string f = snap.PrimaryFanRpm.HasValue ? $"{snap.PrimaryFanRpm}RPM" : "--";
        string modeName = Ux5406AaHardwareSpecs.Modes[_config.ActiveMode].Name;
        string tip = $"ZenControl S14 | {modeName} | {t} | {f}";
        _trayIcon.Text = tip.Length > 63 ? tip[..63] : tip;
        _trayHeaderItem.Text = $"{modeName} · CPU {t} · Fan {f}";

        if (_lastAcState.HasValue && _lastAcState.Value != snap.OnAcPower && _config.AutoSwitchOnPowerChange)
        {
            ThermalMode target = snap.OnAcPower ? _config.AcPowerMode : _config.BatteryPowerMode;
            if (target != _config.ActiveMode)
                await SwitchModeAsync(target, userInitiated: false);
        }
        _lastAcState = snap.OnAcPower;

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
        if (e.Mode == PowerModes.StatusChange && !IsDisposed)
        {
            BeginInvoke(async () =>
            {
                RefreshWindowsPowerUi();
                await PollTelemetryAsync();
            });
        }
        else if (e.Mode == PowerModes.Resume && !IsDisposed)
        {
            BeginInvoke(async () => await SwitchModeAsync(_config.ActiveMode, userInitiated: false));
        }
    }

    private void UpdateHeaderModeBadge(string? winPowerLabel = null)
    {
        var spec = Ux5406AaHardwareSpecs.Modes[_config.ActiveMode];
        string winLabel = winPowerLabel ?? WindowsPowerService.FormatPowerModeLabel(_lastSyncedOverlayGuid ?? _powerService.GetActivePowerModeGuid());
        string shortWin = winLabel switch
        {
            "Best Power Efficiency" => "Efficiency",
            "Best Performance" => "Performance",
            _ => "Balanced"
        };
        _headerModeBadge.Text = $"{spec.Name} · {shortWin}";
        _headerModeBadge.ForeColor = Theme.AccentForMode(_config.ActiveMode);
        _headerModeBadge.BackColor = Theme.BgCard;
    }

    private void UpdateModeAndTrayChrome()
    {
        UpdateHeaderModeBadge();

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

    private bool _cleanedUp;

    private void CleanupResources()
    {
        if (_cleanedUp) return;
        _cleanedUp = true;
        try { _telemetryTimer.Stop(); _telemetryTimer.Dispose(); } catch { }
        try { SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged; } catch { }
        try { _trayIcon.Visible = false; _trayIcon.Dispose(); } catch { }
        try { _telemetryService.Dispose(); } catch { }
        try { _acpi.Dispose(); } catch { }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_forceExit && _config.MinimizeToTrayOnClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        CleanupResources();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            CleanupResources();
        base.Dispose(disposing);
    }
}
