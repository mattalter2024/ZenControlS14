using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.Native;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

/// <summary>
/// Automation &amp; Tray tab using DPI-safe TableLayoutPanel cards so nothing clips or overlaps at high scaling.
/// </summary>
public sealed class AutomationPanel : UserControl
{
    private readonly CheckBox _chkAutoPowerSwitch;
    private readonly ComboBox _cmbAcMode;
    private readonly ComboBox _cmbBatMode;
    private readonly CheckBox _chkStartWithWindows;
    private readonly CheckBox _chkStartMinimized;
    private readonly CheckBox _chkMinimizeToTray;
    private readonly ComboBox _cmbThemeMode;
    private readonly SliderRow _pollIntervalSlider;
    private readonly Label _conflictStatusLabel;

    private bool _suppress;

    public event EventHandler<AutomationSettingsUpdate>? SettingsChanged;

    public sealed record AutomationSettingsUpdate(
        bool AutoSwitchOnPowerChange,
        ThermalMode AcMode,
        ThermalMode BatteryMode,
        bool StartWithWindows,
        bool StartMinimized,
        bool MinimizeToTrayOnClose,
        int TelemetryIntervalMs,
        AppThemeMode ThemeMode);

    private static readonly ThermalMode[] AllModes =
        [ThermalMode.Whisper, ThermalMode.Standard, ThermalMode.Performance, ThermalMode.FullSpeed];

    private static readonly AppThemeMode[] AllThemes =
        [AppThemeMode.Light, AppThemeMode.Dark, AppThemeMode.System];

    public AutomationPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.BgWindow;
        Padding = new Padding(22, 16, 22, 18);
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

        // Card 1: AC / Battery Auto-Profiles
        var powerCard = new RoundedCardPanel();
        var powerStack = UiFactory.CreateCardStack(powerCard);
        powerStack.Controls.Add(UiFactory.Heading("AC / Battery Automatic Profile Switching"), 0, 0);

        _chkAutoPowerSwitch = UiFactory.DarkCheckBox("Automatically switch thermal & CPU profile when plugging/unplugging USB-C PD charger");
        powerStack.Controls.Add(_chkAutoPowerSwitch, 0, 1);

        var modeGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = Theme.BgCard
        };
        modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var lblAc = new Label
        {
            Text = "Plugged In (AC) Profile:",
            Font = Theme.FontBody,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Tag = ThemeRole.TextSecondary,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 16, 10)
        };
        _cmbAcMode = CreateModeCombo();

        var lblBat = new Label
        {
            Text = "On Battery (DC) Profile:",
            Font = Theme.FontBody,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Tag = ThemeRole.TextSecondary,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 16, 6)
        };
        _cmbBatMode = CreateModeCombo();

        modeGrid.Controls.Add(lblAc, 0, 0);
        modeGrid.Controls.Add(_cmbAcMode, 1, 0);
        modeGrid.Controls.Add(lblBat, 0, 1);
        modeGrid.Controls.Add(_cmbBatMode, 1, 1);
        powerStack.Controls.Add(modeGrid, 0, 2);

        root.Controls.Add(powerCard, 0, 0);

        // Card 2: Appearance, Startup, Tray & Polling
        var trayCard = new RoundedCardPanel();
        var trayStack = UiFactory.CreateCardStack(trayCard);
        trayStack.Controls.Add(UiFactory.Heading("Appearance, Windows Startup & System Tray"), 0, 0);

        var themeRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.BgCard,
            Margin = new Padding(0, 2, 0, 8)
        };
        themeRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        themeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var lblTheme = new Label
        {
            Text = "Interface Theme:",
            Font = Theme.FontBody,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Tag = ThemeRole.TextSecondary,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 16, 4)
        };
        _cmbThemeMode = UiFactory.DarkCombo(260);
        _cmbThemeMode.Items.AddRange(["Light Mode (High Contrast)", "Dark Mode (OLED)", "Follow Windows 11 Setting"]);
        _cmbThemeMode.SelectedIndex = 0;
        themeRow.Controls.Add(lblTheme, 0, 0);
        themeRow.Controls.Add(_cmbThemeMode, 1, 0);

        _chkStartWithWindows = UiFactory.DarkCheckBox("Launch ZenControl S14 automatically when Windows starts (user-level Run key)");
        _chkStartMinimized = UiFactory.DarkCheckBox("Start minimized to system tray");
        _chkMinimizeToTray = UiFactory.DarkCheckBox("Minimize to system tray when closing window (use tray menu → Exit to quit)");
        _pollIntervalSlider = new SliderRow("Telemetry & Smart Governor Poll Interval", 1000, 5000, 1500, v => $"{v / 1000.0:F1} s", 500);

        trayStack.Controls.Add(themeRow, 0, 1);
        trayStack.Controls.Add(_chkStartWithWindows, 0, 2);
        trayStack.Controls.Add(_chkStartMinimized, 0, 3);
        trayStack.Controls.Add(_chkMinimizeToTray, 0, 4);
        trayStack.Controls.Add(_pollIntervalSlider, 0, 5);

        root.Controls.Add(trayCard, 0, 1);

        // Card 3: ASUS Conflict Monitor
        var conflictCard = new RoundedCardPanel();
        var conflictStack = UiFactory.CreateCardStack(conflictCard);
        conflictStack.Controls.Add(UiFactory.Heading("ASUS Background Service Conflict Monitor"), 0, 0);

        _conflictStatusLabel = UiFactory.Description("Checking running ASUS background processes...");
        conflictStack.Controls.Add(_conflictStatusLabel, 0, 1);

        var btnRecheck = new ZenButton("Re-check Services");
        btnRecheck.Click += (_, _) => RefreshConflictCheck();
        conflictStack.Controls.Add(btnRecheck, 0, 2);

        root.Controls.Add(conflictCard, 0, 2);
        Controls.Add(root);

        EventHandler onChange = (_, _) => EmitChanged();
        _chkAutoPowerSwitch.CheckedChanged += onChange;
        _cmbAcMode.SelectedIndexChanged += onChange;
        _cmbBatMode.SelectedIndexChanged += onChange;
        _cmbThemeMode.SelectedIndexChanged += onChange;
        _chkStartWithWindows.CheckedChanged += onChange;
        _chkStartMinimized.CheckedChanged += onChange;
        _chkMinimizeToTray.CheckedChanged += onChange;
        _pollIntervalSlider.ValueChanged += onChange;
    }

    public void LoadConfig(AppConfig config)
    {
        _suppress = true;
        try
        {
            _chkAutoPowerSwitch.Checked = config.AutoSwitchOnPowerChange;
            _cmbAcMode.SelectedIndex = Math.Max(0, Array.IndexOf(AllModes, config.AcPowerMode));
            _cmbBatMode.SelectedIndex = Math.Max(0, Array.IndexOf(AllModes, config.BatteryPowerMode));
            _cmbThemeMode.SelectedIndex = Math.Max(0, Array.IndexOf(AllThemes, config.ThemeMode));
            _chkStartWithWindows.Checked = config.StartWithWindows;
            _chkStartMinimized.Checked = config.StartMinimizedToTray;
            _chkMinimizeToTray.Checked = config.MinimizeToTrayOnClose;
            _pollIntervalSlider.Value = Math.Clamp(config.TelemetryIntervalMs, 1000, 5000);
            RefreshConflictCheck();
        }
        finally
        {
            _suppress = false;
        }
    }

    public void RefreshConflictCheck()
    {
        var conflicts = WindowsPowerService.DetectConflictingAsusProcesses();
        if (conflicts.Count == 0)
        {
            _conflictStatusLabel.ForeColor = Theme.AccentEmerald;
            _conflictStatusLabel.Text = "No conflicting ASUS fan/mode services detected. ZenControl S14 has clean ownership of ATKACPI thermal writes.";
        }
        else
        {
            _conflictStatusLabel.ForeColor = Theme.AccentAmber;
            _conflictStatusLabel.Text =
                $"Detected running ASUS process(es): {string.Join(", ", conflicts)}.\n" +
                "Tip: MyASUS / AsusOptimization shares the same ATKACPI registers — if fan profiles revert, stop AsusOptimization in Services (services.msc).";
        }
    }

    private void EmitChanged()
    {
        if (_suppress) return;
        SettingsChanged?.Invoke(this, new AutomationSettingsUpdate(
            _chkAutoPowerSwitch.Checked,
            AllModes[Math.Clamp(_cmbAcMode.SelectedIndex, 0, AllModes.Length - 1)],
            AllModes[Math.Clamp(_cmbBatMode.SelectedIndex, 0, AllModes.Length - 1)],
            _chkStartWithWindows.Checked,
            _chkStartMinimized.Checked,
            _chkMinimizeToTray.Checked,
            _pollIntervalSlider.Value,
            AllThemes[Math.Clamp(_cmbThemeMode.SelectedIndex, 0, AllThemes.Length - 1)]));
    }

    private static ComboBox CreateModeCombo()
    {
        var cb = UiFactory.DarkCombo(260);
        foreach (var mode in AllModes)
            cb.Items.Add(Ux5406AaHardwareSpecs.Modes[mode].Name);
        cb.SelectedIndex = 1;
        return cb;
    }
}
