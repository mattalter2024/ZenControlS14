using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI;

/// <summary>
/// High-contrast Light (Scandinavian Ceramic) and Dark (Antrim OLED) palettes.
/// </summary>
public sealed record ThemePalette(
    bool IsDark,
    Color BgWindow,
    Color BgSidebar,
    Color BgCard,
    Color BgCardHover,
    Color BgInput,
    Color Border,
    Color BorderSubtle,
    Color GridLine,
    Color TextPrimary,
    Color TextSecondary,
    Color TextMuted,
    Color AccentCyan,
    Color AccentEmerald,
    Color AccentAmber,
    Color AccentCoral,
    Color AccentViolet,
    Color PrimaryButtonBg,
    Color PrimaryButtonHoverBg,
    Color PrimaryButtonText,
    Color SecondaryButtonBg,
    Color SecondaryButtonHoverBg,
    Color TooltipBg);

/// <summary>
/// DPI scaling helpers so custom-painted coordinates, padding, heights, and column widths
/// match point-sized GDI+ fonts cleanly at 100%, 125%, 150%, 175%, and 200% Windows scaling.
/// </summary>
public static class Dpi
{
    public static float Factor(Control? c) => c is not null && c.DeviceDpi > 0 ? c.DeviceDpi / 96f : 1f;
    public static int Scale(int logicalPx, Control? c) => (int)Math.Round(logicalPx * Factor(c));
    public static float ScaleF(float logicalPx, Control? c) => logicalPx * Factor(c);

    public static Padding Pad(int all, Control? c)
    {
        int s = Scale(all, c);
        return new Padding(s);
    }

    public static Padding Pad(int left, int top, int right, int bottom, Control? c) =>
        new(Scale(left, c), Scale(top, c), Scale(right, c), Scale(bottom, c));
}

public static class Theme
{
    public static readonly ThemePalette LightPalette = new(
        IsDark: false,
        BgWindow: Color.FromArgb(241, 245, 249),
        BgSidebar: Color.FromArgb(255, 255, 255),
        BgCard: Color.FromArgb(255, 255, 255),
        BgCardHover: Color.FromArgb(238, 244, 250),
        BgInput: Color.FromArgb(248, 250, 252),
        Border: Color.FromArgb(203, 213, 225),
        BorderSubtle: Color.FromArgb(226, 232, 240),
        GridLine: Color.FromArgb(226, 232, 240),
        TextPrimary: Color.FromArgb(15, 23, 42),
        TextSecondary: Color.FromArgb(51, 65, 85),
        TextMuted: Color.FromArgb(71, 85, 105),
        AccentCyan: Color.FromArgb(2, 132, 199),
        AccentEmerald: Color.FromArgb(5, 150, 105),
        AccentAmber: Color.FromArgb(217, 119, 6),
        AccentCoral: Color.FromArgb(225, 29, 72),
        AccentViolet: Color.FromArgb(124, 58, 237),
        PrimaryButtonBg: Color.FromArgb(2, 132, 199),
        PrimaryButtonHoverBg: Color.FromArgb(3, 105, 161),
        PrimaryButtonText: Color.White,
        SecondaryButtonBg: Color.FromArgb(241, 245, 249),
        SecondaryButtonHoverBg: Color.FromArgb(226, 232, 240),
        TooltipBg: Color.FromArgb(245, 255, 255, 255));

    public static readonly ThemePalette DarkPalette = new(
        IsDark: true,
        BgWindow: Color.FromArgb(15, 18, 24),
        BgSidebar: Color.FromArgb(21, 25, 33),
        BgCard: Color.FromArgb(27, 32, 42),
        BgCardHover: Color.FromArgb(36, 43, 56),
        BgInput: Color.FromArgb(19, 23, 31),
        Border: Color.FromArgb(58, 68, 86),
        BorderSubtle: Color.FromArgb(42, 50, 65),
        GridLine: Color.FromArgb(44, 52, 68),
        TextPrimary: Color.FromArgb(248, 250, 252),
        TextSecondary: Color.FromArgb(203, 213, 225),
        TextMuted: Color.FromArgb(156, 168, 186),
        AccentCyan: Color.FromArgb(56, 189, 248),
        AccentEmerald: Color.FromArgb(52, 211, 153),
        AccentAmber: Color.FromArgb(251, 191, 36),
        AccentCoral: Color.FromArgb(251, 113, 133),
        AccentViolet: Color.FromArgb(167, 139, 250),
        PrimaryButtonBg: Color.FromArgb(14, 116, 144),
        PrimaryButtonHoverBg: Color.FromArgb(8, 145, 178),
        PrimaryButtonText: Color.White,
        SecondaryButtonBg: Color.FromArgb(36, 43, 56),
        SecondaryButtonHoverBg: Color.FromArgb(49, 58, 75),
        TooltipBg: Color.FromArgb(240, 18, 22, 30));

    private static ThemePalette _current = LightPalette;

    public static ThemePalette Current => _current;
    public static bool IsDark => _current.IsDark;

    public static event EventHandler? ThemeChanged;

    public static void SetDarkMode(bool isDark)
    {
        var next = isDark ? DarkPalette : LightPalette;
        if (ReferenceEquals(_current, next)) return;
        _current = next;
        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    public static Color BgWindow => _current.BgWindow;
    public static Color BgSidebar => _current.BgSidebar;
    public static Color BgCard => _current.BgCard;
    public static Color BgCardHover => _current.BgCardHover;
    public static Color BgInput => _current.BgInput;
    public static Color Border => _current.Border;
    public static Color BorderSubtle => _current.BorderSubtle;
    public static Color GridLine => _current.GridLine;
    public static Color TextPrimary => _current.TextPrimary;
    public static Color TextSecondary => _current.TextSecondary;
    public static Color TextMuted => _current.TextMuted;
    public static Color AccentCyan => _current.AccentCyan;
    public static Color AccentEmerald => _current.AccentEmerald;
    public static Color AccentAmber => _current.AccentAmber;
    public static Color AccentCoral => _current.AccentCoral;
    public static Color AccentViolet => _current.AccentViolet;
    public static Color PrimaryButtonBg => _current.PrimaryButtonBg;
    public static Color PrimaryButtonHoverBg => _current.PrimaryButtonHoverBg;
    public static Color PrimaryButtonText => _current.PrimaryButtonText;
    public static Color SecondaryButtonBg => _current.SecondaryButtonBg;
    public static Color SecondaryButtonHoverBg => _current.SecondaryButtonHoverBg;
    public static Color TooltipBg => _current.TooltipBg;

    private static Font CreateSafeFont(float size, FontStyle style, params string[] preferredFamilies)
    {
        foreach (string familyName in preferredFamilies)
        {
            try
            {
                using var family = new FontFamily(familyName);
                if (family.IsStyleAvailable(style))
                    return new Font(familyName, size, style);
            }
            catch
            {
                // Font family not installed or GDI+ cannot instantiate this style
            }
        }

        // Fallback to any available style on Segoe UI or the OS default UI font
        try
        {
            using var fallback = new FontFamily("Segoe UI");
            FontStyle safeStyle = fallback.IsStyleAvailable(style) ? style : FontStyle.Regular;
            return new Font("Segoe UI", size, safeStyle);
        }
        catch
        {
            var sys = SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont;
            return new Font(sys.FontFamily, size, FontStyle.Regular);
        }
    }

    private static readonly string[] DisplayRegularFamilies = ["Segoe UI Variable Display", "Segoe UI"];
    private static readonly string[] DisplayBoldFamilies = ["Segoe UI Variable Display", "Segoe UI"];
    private static readonly string[] TextRegularFamilies = ["Segoe UI Variable Text", "Segoe UI"];
    private static readonly string[] TextBoldFamilies = ["Segoe UI Variable Text", "Segoe UI"];
    private static readonly string[] MonoFamilies = ["Cascadia Mono", "Consolas", "Courier New"];

    // Spacious Windows 11 Fluent typography scale — verified GDI+-safe at 100%..200% DPI
    public static readonly Font FontBrand = CreateSafeFont(13.5f, FontStyle.Bold, DisplayBoldFamilies);
    public static readonly Font FontHeading = CreateSafeFont(12f, FontStyle.Bold, DisplayBoldFamilies);
    public static readonly Font FontSubheading = CreateSafeFont(10.5f, FontStyle.Bold, TextBoldFamilies);
    public static readonly Font FontBody = CreateSafeFont(10f, FontStyle.Regular, TextRegularFamilies);
    public static readonly Font FontSmall = CreateSafeFont(9.25f, FontStyle.Regular, TextRegularFamilies);
    public static readonly Font FontCaptionBold = CreateSafeFont(8.75f, FontStyle.Bold, TextBoldFamilies);
    public static readonly Font FontMetric = CreateSafeFont(20.5f, FontStyle.Bold, DisplayBoldFamilies);
    public static readonly Font FontTab = CreateSafeFont(9.75f, FontStyle.Regular, TextRegularFamilies);
    public static readonly Font FontTabActive = CreateSafeFont(9.75f, FontStyle.Bold, TextBoldFamilies);
    public static readonly Font FontButton = CreateSafeFont(9.5f, FontStyle.Regular, TextRegularFamilies);
    public static readonly Font FontButtonBold = CreateSafeFont(9.5f, FontStyle.Bold, TextBoldFamilies);
    public static readonly Font FontMono = CreateSafeFont(9.5f, FontStyle.Regular, MonoFamilies);
    public static readonly Font FontMonoBold = CreateSafeFont(10.25f, FontStyle.Bold, MonoFamilies);

    public static Color AccentForMode(ThermalMode mode) => mode switch
    {
        ThermalMode.Whisper => AccentEmerald,
        ThermalMode.Standard => AccentCyan,
        ThermalMode.Performance => AccentAmber,
        ThermalMode.FullSpeed => AccentCoral,
        _ => AccentCyan
    };

    public static Color ColorForTemperature(double? tempC)
    {
        if (!tempC.HasValue) return TextSecondary;
        if (tempC.Value < 58) return AccentEmerald;
        if (tempC.Value < 76) return AccentCyan;
        if (tempC.Value < 88) return AccentAmber;
        return AccentCoral;
    }

    public static Color Blend(Color baseColor, Color accent, float amount)
    {
        int r = (int)Math.Clamp(baseColor.R + (accent.R - baseColor.R) * amount, 0, 255);
        int g = (int)Math.Clamp(baseColor.G + (accent.G - baseColor.G) * amount, 0, 255);
        int b = (int)Math.Clamp(baseColor.B + (accent.B - baseColor.B) * amount, 0, 255);
        return Color.FromArgb(r, g, b);
    }

    public static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        if (radius <= 0 || bounds.Width < d || bounds.Height < d)
        {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Icon CreateModeIcon(ThermalMode mode)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        Color accent = AccentForMode(mode);
        Color hubBg = IsDark ? Color.FromArgb(24, 28, 36) : Color.White;
        using var bgBrush = new SolidBrush(hubBg);
        using var ringPen = new Pen(accent, 2.5f);
        g.FillEllipse(bgBrush, 2, 2, 28, 28);
        g.DrawEllipse(ringPen, 3, 3, 26, 26);

        using var bladeBrush = new SolidBrush(accent);
        g.TranslateTransform(16, 16);
        for (int i = 0; i < 3; i++)
            g.FillPie(bladeBrush, -9, -9, 18, 18, i * 120 - 15, 58);

        using var hubBrush = new SolidBrush(hubBg);
        g.FillEllipse(hubBrush, -3.5f, -3.5f, 7, 7);

        IntPtr hIcon = bmp.GetHicon();
        using var temp = Icon.FromHandle(hIcon);
        return (Icon)temp.Clone();
    }
}
