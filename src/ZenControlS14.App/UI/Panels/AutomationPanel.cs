using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.Native;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

public sealed class AutomationPanel : UserControl
{
    private readonly CheckBox _chkAutoPowerSwitch;
    private readonly ComboBox _cmbAcMode;
    private readonly ComboBox _cmbBatMode;
    private readonly CheckBox _chkStartWithWindows;
    private readonly CheckBox _chkStartMinimized;
    private readonly CheckBox _chkMinimizeToTray;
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
        int TelemetryIntervalMs);

    private static readonly ThermalMode[] AllModes =
        [ThermalMode.Whisper, ThermalMode.Standard, ThermalMode.Performance, ThermalMode.FullSpeed];

    public AutomationPanel()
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

        // Card 1: AC / Battery Auto-Profiles
        var powerCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 160,
            Margin = new Padding(0, 0, 0, 14)
        };

        var pTitle = new Label
        {
            Text = "AC / Battery Automatic Profile Switching",
            Font = Theme.FontHeading,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 12)
        };

        _chkAutoPowerSwitch = new CheckBox
        {
            Text = "Automatically switch thermal & CPU profile when plugging/unplugging USB-C PD charger",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 44)
        };

        var lblAc = new Label
        {
            Text = "Plugged In (AC) Profile:",
            Font = Theme.FontBody,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 82)
        };
        _cmbAcMode = CreateModeCombo(new Point(200, 78));

        var lblBat = new Label
        {
            Text = "On Battery (DC) Profile:",
            Font = Theme.FontBody,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 118)
        };
        _cmbBatMode = CreateModeCombo(new Point(200, 114));

        powerCard.Controls.AddRange([pTitle, _chkAutoPowerSwitch, lblAc, _cmbAcMode, lblBat, _cmbBatMode]);
        stack.Controls.Add(powerCard, 0, 0);

        // Card 2: Startup & System Tray Behavior
        var trayCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 200,
            Margin = new Padding(0, 0, 0, 14)
        };

        var tTitle = new Label
        {
            Text = "Windows Startup, Tray & Polling",
            Font = Theme.FontHeading,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 12)
        };

        _chkStartWithWindows = new CheckBox
        {
            Text = "Launch ZenControl S14 automatically when Windows starts (user-level Run key)",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 44)
        };
        _chkStartMinimized = new CheckBox
        {
            Text = "Start minimized to system tray",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 72)
        };
        _chkMinimizeToTray = new CheckBox
        {
            Text = "Minimize to system tray when closing window (use tray menu → Exit to quit)",
            Font = Theme.FontBody,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 100)
        };

        _pollIntervalSlider = new SliderRow("Telemetry & Smart Governor Poll Interval", 1000, 5000, 1500, v => $"{v / 1000.0:F1} s", 500)
        {
            Dock = DockStyle.None,
            Location = new Point(14, 134),
            Size = new Size(520, 46),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        trayCard.Controls.AddRange([tTitle, _chkStartWithWindows, _chkStartMinimized, _chkMinimizeToTray, _pollIntervalSlider]);
        stack.Controls.Add(trayCard, 0, 1);

        // Card 3: Conflicting ASUS Background Services Check
        var conflictCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 148,
            Margin = new Padding(0, 0, 0, 8)
        };

        var cTitle = new Label
        {
            Text = "ASUS Background Service Conflict Monitor",
            Font = Theme.FontSubheading,
            ForeColor = Theme.TextPrimary,
            BackColor = Theme.BgCard,
            AutoSize = true,
            Location = new Point(14, 12)
        };

        _conflictStatusLabel = new Label
        {
            Text = "Checking running ASUS processes...",
            Font = Theme.FontBody,
            ForeColor = Theme.TextSecondary,
            BackColor = Theme.BgCard,
            Size = new Size(710, 54),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Location = new Point(14, 38)
        };

        var btnRecheck = new ZenButton("Re-check Services")
        {
            Location = new Point(14, 102),
            Width = 148,
            Height = 30
        };
        btnRecheck.Click += (_, _) => RefreshConflictCheck();

        conflictCard.Controls.AddRange([cTitle, _conflictStatusLabel, btnRecheck]);
        stack.Controls.Add(conflictCard, 0, 2);

        Controls.Add(stack);

        EventHandler onChange = (_, _) => EmitChanged();
        _chkAutoPowerSwitch.CheckedChanged += onChange;
        _cmbAcMode.SelectedIndexChanged += onChange;
        _cmbBatMode.SelectedIndexChanged += onChange;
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
            _cmbAcMode.SelectedIndex = Array.IndexOf(AllModes, config.AcPowerMode);
            _cmbBatMode.SelectedIndex = Array.IndexOf(AllModes, config.BatteryPowerMode);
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
            _pollIntervalSlider.Value));
    }

    private static ComboBox CreateModeCombo(Point location)
    {
        var cb = new ComboBox
        {
            Location = location,
            Width = 240,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.BgInput,
            ForeColor = Theme.TextPrimary,
            FlatStyle = FlatStyle.Flat,
            Font = Theme.FontBody
        };
        foreach (var mode in AllModes)
            cb.Items.Add(Ux5406AaHardwareSpecs.Modes[mode].Name);
        cb.SelectedIndex = 1;
        return cb;
    }
}
