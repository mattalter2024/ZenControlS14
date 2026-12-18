using System.Drawing;
using System.Windows.Forms;
using ZenControlS14.App.UI.Controls;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI.Panels;

/// <summary>
/// Dedicated Fan Tuning tab: 2026 Firmware Fan Hysteresis (0x00110034) + Smart Thermal-Mode Auto-Governor fallback.
/// </summary>
public sealed class FanTuningPanel : UserControl
{
    private readonly CheckBox _chkApplyHysteresis;
    private readonly SliderRow _hystUpSlider;
    private readonly SliderRow _hystDownSlider;
    private readonly Label _hystSupportLabel;
    private readonly ZenButton _btnApplyHysteresis;

    private readonly CheckBox _chkSmartFallback;
    private readonly SliderRow _stdTempSlider;
    private readonly SliderRow _perfTempSlider;
    private readonly SliderRow _fullTempSlider;
    private readonly SliderRow _fallbackHystSlider;

    private FanProfileSettings _editingProfile = new();
    private SmartModeFallbackConfig _editingFallback = new();
    private bool _suppress;

    public event EventHandler<FanProfileSettings>? HysteresisApplyRequested;
    public event EventHandler<SmartModeFallbackConfig>? SmartFallbackChanged;

    public FanTuningPanel()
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

        // Card 1: 2026 Fan Hysteresis (0x00110034)
        var hystCard = new RoundedCardPanel();
        var hystStack = UiFactory.CreateCardStack(hystCard);

        hystStack.Controls.Add(UiFactory.Heading("2026 Firmware Fan Hysteresis (0x00110034)"), 0, 0);
        _hystSupportLabel = UiFactory.Description("Dampens short Panther Lake turbo spikes so fans don't surge unnecessarily.");
        hystStack.Controls.Add(_hystSupportLabel, 0, 1);

        _chkApplyHysteresis = UiFactory.DarkCheckBox("Send custom hysteresis lag when applying this profile");
        hystStack.Controls.Add(_chkApplyHysteresis, 0, 2);

        _hystUpSlider = new SliderRow("Spin-Up Delay (ramp dampening)", 0, 10, 3, v => $"{v} s", 1);
        _hystDownSlider = new SliderRow("Spin-Down Delay (cool-down tail)", 0, 10, 6, v => $"{v} s", 1);
        hystStack.Controls.Add(_hystUpSlider, 0, 3);
        hystStack.Controls.Add(_hystDownSlider, 0, 4);

        _btnApplyHysteresis = new ZenButton("Apply Hysteresis", primary: true, () => Theme.AccentCyan)
        {
            Margin = new Padding(0, 6, 0, 0)
        };
        _btnApplyHysteresis.Click += (_, _) =>
        {
            _editingProfile.ApplyHysteresis = _chkApplyHysteresis.Checked;
            _editingProfile.HysteresisUp = _hystUpSlider.Value;
            _editingProfile.HysteresisDown = _hystDownSlider.Value;
            HysteresisApplyRequested?.Invoke(this, _editingProfile);
        };
        hystStack.Controls.Add(_btnApplyHysteresis, 0, 5);

        root.Controls.Add(hystCard, 0, 0);

        // Card 2: Smart Thermal-Mode Auto-Governor (Fallback)
        var fbCard = new RoundedCardPanel();
        var fbStack = UiFactory.CreateCardStack(fbCard);

        fbStack.Controls.Add(UiFactory.Heading("Smart Thermal-Mode Auto-Governor (Universal Fallback)"), 0, 0);
        fbStack.Controls.Add(UiFactory.Description(
            "Works on every UX5406AA BIOS revision (even if direct EC fan curves are locked): automatically steps between Whisper, Standard, Performance, and Full-Speed based on live CPU temperature."), 0, 1);

        _chkSmartFallback = UiFactory.DarkCheckBox("Enable automatic thermal mode steering", ThemeRole.AccentEmerald);
        fbStack.Controls.Add(_chkSmartFallback, 0, 2);

        _stdTempSlider = new SliderRow("Whisper → Standard entry threshold", 45, 75, 58, v => $"{v} °C", 5);
        _perfTempSlider = new SliderRow("Standard → Performance entry threshold", 60, 88, 74, v => $"{v} °C", 5);
        _fullTempSlider = new SliderRow("Performance → Full-Speed entry threshold", 75, 96, 86, v => $"{v} °C", 5);
        _fallbackHystSlider = new SliderRow("Step-down hysteresis margin", 3, 15, 6, v => $"-{v} °C", 2);

        fbStack.Controls.Add(_stdTempSlider, 0, 3);
        fbStack.Controls.Add(_perfTempSlider, 0, 4);
        fbStack.Controls.Add(_fullTempSlider, 0, 5);
        fbStack.Controls.Add(_fallbackHystSlider, 0, 6);

        EventHandler emitFallback = (_, _) =>
        {
            if (_suppress) return;
            _editingFallback.Enabled = _chkSmartFallback.Checked;
            _editingFallback.StandardEntryTempC = _stdTempSlider.Value;
            _editingFallback.PerformanceEntryTempC = Math.Max(_stdTempSlider.Value + 5, _perfTempSlider.Value);
            _editingFallback.FullSpeedEntryTempC = Math.Max(_editingFallback.PerformanceEntryTempC + 5, _fullTempSlider.Value);
            _editingFallback.HysteresisDeltaC = _fallbackHystSlider.Value;
            SmartFallbackChanged?.Invoke(this, _editingFallback);
        };

        _chkSmartFallback.CheckedChanged += emitFallback;
        _stdTempSlider.ValueChanged += emitFallback;
        _perfTempSlider.ValueChanged += emitFallback;
        _fullTempSlider.ValueChanged += emitFallback;
        _fallbackHystSlider.ValueChanged += emitFallback;

        root.Controls.Add(fbCard, 0, 1);
        Controls.Add(root);
    }

    public void LoadState(FanProfileSettings profile, SmartModeFallbackConfig fallback, HardwareCapabilities caps)
    {
        _suppress = true;
        try
        {
            _editingProfile = profile;
            _editingFallback = fallback;

            _chkApplyHysteresis.Checked = profile.ApplyHysteresis;
            _chkApplyHysteresis.Enabled = caps.SupportsFanHysteresis;
            _hystUpSlider.Value = profile.HysteresisUp;
            _hystDownSlider.Value = profile.HysteresisDown;
            _hystUpSlider.SliderEnabled = caps.SupportsFanHysteresis;
            _hystDownSlider.SliderEnabled = caps.SupportsFanHysteresis;
            _btnApplyHysteresis.Enabled = caps.SupportsFanHysteresis;

            _hystSupportLabel.Text = caps.SupportsFanHysteresis
                ? "2026 fan hysteresis endpoint (0x00110034) is supported by your BIOS."
                : "Endpoint 0x00110034 was not reported by your current BIOS revision.";

            _chkSmartFallback.Checked = fallback.Enabled;
            _stdTempSlider.Value = fallback.StandardEntryTempC;
            _perfTempSlider.Value = fallback.PerformanceEntryTempC;
            _fullTempSlider.Value = fallback.FullSpeedEntryTempC;
            _fallbackHystSlider.Value = fallback.HysteresisDeltaC;
        }
        finally
        {
            _suppress = false;
        }
    }
}
