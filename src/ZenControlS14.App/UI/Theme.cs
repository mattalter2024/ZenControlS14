using System.Drawing;
using System.Drawing.Drawing2D;
using ZenControlS14.Core.Models;

namespace ZenControlS14.App.UI;

/// <summary>
/// Zenbook S 14 Ceraluminum-inspired dark theme palette, fonts, and GDI+ drawing helpers.
/// </summary>
public static class Theme
{
    // Backgrounds (Antrim / Zumaia matte charcoal)
    public static readonly Color BgWindow = Color.FromArgb(16, 18, 22);
    public static readonly Color BgSidebar = Color.FromArgb(20, 23, 29);
    public static readonly Color BgCard = Color.FromArgb(25, 29, 37);
    public static readonly Color BgCardHover = Color.FromArgb(32, 37, 47);
    public static readonly Color BgInput = Color.FromArgb(18, 21, 27);
    public static readonly Color Border = Color.FromArgb(42, 48, 60);
    public static readonly Color BorderSubtle = Color.FromArgb(31, 36, 46);

    // Typography
    public static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
    public static readonly Color TextSecondary = Color.FromArgb(156, 163, 175);
    public static readonly Color TextMuted = Color.FromArgb(107, 114, 128);

    // Semantic accents
    public static readonly Color AccentCyan = Color.FromArgb(56, 189, 248);     // Fans & Standard
    public static readonly Color AccentEmerald = Color.FromArgb(52, 211, 153);  // Whisper & Battery OK
    public static readonly Color AccentAmber = Color.FromArgb(245, 158, 11);    // Performance & CPU Power
    public static readonly Color AccentCoral = Color.FromArgb(251, 113, 133);   // Full-Speed & Hot
    public static readonly Color AccentViolet = Color.FromArgb(167, 139, 250);  // Secondary Fan / Diagnostics

    // Fonts
    public static readonly Font FontBrand = new("Segoe UI", 13.5f, FontStyle.Bold);
    public static readonly Font FontHeading = new("Segoe UI", 11.5f, FontStyle.Bold);
    public static readonly Font FontSubheading = new("Segoe UI", 9.5f, FontStyle.Bold);
    public static readonly Font FontBody = new("Segoe UI", 9.2f, FontStyle.Regular);
    public static readonly Font FontSmall = new("Segoe UI", 8.2f, FontStyle.Regular);
    public static readonly Font FontMetric = new("Segoe UI", 18f, FontStyle.Bold);
    public static readonly Font FontMono = new("Consolas", 9f, FontStyle.Regular);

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

    public static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        if (radius <= 0)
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

    /// <summary>
    /// Generates a crisp vector tray/window icon representing the active thermal mode.
    /// </summary>
    public static Icon CreateModeIcon(ThermalMode mode)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        Color accent = AccentForMode(mode);
        using var bgBrush = new SolidBrush(Color.FromArgb(24, 28, 36));
        using var ringPen = new Pen(accent, 2.5f);
        g.FillEllipse(bgBrush, 2, 2, 28, 28);
        g.DrawEllipse(ringPen, 3, 3, 26, 26);

        // Stylized 3-blade rotor inside ring
        using var bladeBrush = new SolidBrush(accent);
        g.TranslateTransform(16, 16);
        for (int i = 0; i < 3; i++)
        {
            g.FillPie(bladeBrush, -9, -9, 18, 18, i * 120 - 15, 58);
        }
        using var hubBrush = new SolidBrush(Color.FromArgb(24, 28, 36));
        g.FillEllipse(hubBrush, -3.5f, -3.5f, 7, 7);

        IntPtr hIcon = bmp.GetHicon();
        using var temp = Icon.FromHandle(hIcon);
        return (Icon)temp.Clone();
    }
}
