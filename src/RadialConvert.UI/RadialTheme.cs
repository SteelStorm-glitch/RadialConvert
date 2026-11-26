using System.Windows;
using System.Windows.Media;
using RadialConvert.Core.Settings;

namespace RadialConvert.UI;

public sealed class RadialThemePalette
{
    public required Brush HubBackground { get; init; }
    public required Brush HubBorder { get; init; }
    public required Brush SectorBackground { get; init; }
    public required Brush SectorHoverBackground { get; init; }
    public required Brush SectorBorder { get; init; }
    public required Brush FanBackground { get; init; }
    public required Brush FanHoverBackground { get; init; }
    public required Brush FanBorder { get; init; }
    public required Brush TextPrimary { get; init; }
    public required Brush TextSecondary { get; init; }
    public required Brush AccentBrush { get; init; }
    public required Color AccentColorValue { get; init; }
    public required Color SurfaceTopColor { get; init; }
    public required Color SurfaceBottomColor { get; init; }
    public required bool IsLight { get; init; }
    public string? SeasonTag { get; init; }

    public static RadialThemePalette FromSettings(AppSettings settings)
    {
        var accent = ParseColor(settings.AccentColor, Color.FromRgb(79, 140, 255));
        var op = Math.Clamp(settings.BackgroundOpacity, 0.4, 1.0);
        byte ScaleAlpha(byte baseAlpha) => (byte)Math.Clamp((int)Math.Round(baseAlpha * op), 28, 255);

        var preset = ThemePresets.FindById(settings.ThemePresetId);
        if (preset is not null)
        {
            return FromPreset(preset, accent, ScaleAlpha);
        }

        return settings.Theme switch
        {
            RadialThemeMode.LiquidGlass => FromPreset(ThemePresets.All[0], accent, ScaleAlpha),
            RadialThemeMode.Light => FromPreset(ThemePresets.All[^1], accent, ScaleAlpha),
            RadialThemeMode.Glass => FromPreset(ThemePresets.All[1], accent, ScaleAlpha),
            _ => FromPreset(ThemePresets.All[8], accent, ScaleAlpha)
        };
    }

    private static RadialThemePalette FromPreset(ThemePreset preset, Color accent, Func<byte, byte> scaleAlpha)
    {
        var top = ParseColor(preset.SurfaceTopHex, Color.FromRgb(48, 56, 74));
        var bottom = ParseColor(preset.SurfaceBottomHex, Color.FromRgb(20, 24, 34));

        if (!preset.IsLightText)
        {
            return new RadialThemePalette
            {
                HubBackground = FreezeVerticalGradient(
                    Color.FromArgb(scaleAlpha(250), top.R, top.G, top.B),
                    Color.FromArgb(scaleAlpha(242), bottom.R, bottom.G, bottom.B)),
                HubBorder = FreezeVerticalGradient(
                    Color.FromArgb(245, 255, 255, 255),
                    Color.FromArgb(190, 188, 200, 220)),
                SectorBackground = FreezeVerticalGradient(
                    Color.FromArgb(scaleAlpha(244), top.R, top.G, top.B),
                    Color.FromArgb(scaleAlpha(235), bottom.R, bottom.G, bottom.B)),
                SectorHoverBackground = FreezeVerticalGradient(
                    Blend(top, accent, 0.22, scaleAlpha(255)),
                    Blend(bottom, accent, 0.30, scaleAlpha(250))),
                SectorBorder = FreezeVerticalGradient(
                    Color.FromArgb(230, 255, 255, 255),
                    Color.FromArgb(180, 185, 198, 218)),
                FanBackground = FreezeVerticalGradient(
                    Color.FromArgb(scaleAlpha(248), top.R, top.G, top.B),
                    Color.FromArgb(scaleAlpha(240), bottom.R, bottom.G, bottom.B)),
                FanHoverBackground = FreezeVerticalGradient(
                    Blend(Color.FromRgb(255, 255, 255), accent, 0.80, 255),
                    Color.FromArgb(255, accent.R, accent.G, accent.B)),
                FanBorder = FreezeBrush(Color.FromArgb(220, accent.R, accent.G, accent.B)),
                TextPrimary = FreezeBrush(Color.FromRgb(22, 28, 40)),
                TextSecondary = FreezeBrush(Color.FromRgb(86, 98, 120)),
                AccentBrush = FreezeBrush(accent),
                AccentColorValue = accent,
                SurfaceTopColor = top,
                SurfaceBottomColor = bottom,
                IsLight = true,
                SeasonTag = preset.SeasonTag
            };
        }

        var isLiquid = preset.BaseMode == RadialThemeMode.LiquidGlass;
        var hubTop = Lighten(top, 0.14);
        var sectorTop = Lighten(top, 0.10);
        var sectorHoverTop = Blend(Lighten(top, 0.22), accent, 0.48, scaleAlpha(242));
        var sectorHoverBot = Blend(bottom, accent, 0.42, scaleAlpha(228));

        return new RadialThemePalette
        {
            HubBackground = FreezeVerticalGradient(
                Color.FromArgb(scaleAlpha(isLiquid ? (byte)236 : (byte)245), hubTop.R, hubTop.G, hubTop.B),
                Color.FromArgb(scaleAlpha(isLiquid ? (byte)216 : (byte)234), bottom.R, bottom.G, bottom.B)),
            HubBorder = isLiquid
                ? FreezeVerticalGradient(Color.FromArgb(230, 255, 255, 255), Color.FromArgb(75, 255, 255, 255))
                : FreezeBrush(Color.FromArgb(170, 255, 255, 255)),
            SectorBackground = FreezeVerticalGradient(
                Color.FromArgb(scaleAlpha(isLiquid ? (byte)216 : (byte)232), sectorTop.R, sectorTop.G, sectorTop.B),
                Color.FromArgb(scaleAlpha(isLiquid ? (byte)192 : (byte)218), bottom.R, bottom.G, bottom.B)),
            SectorHoverBackground = FreezeVerticalGradient(sectorHoverTop, sectorHoverBot),
            SectorBorder = isLiquid
                ? FreezeVerticalGradient(Color.FromArgb(210, 255, 255, 255), Color.FromArgb(55, 255, 255, 255))
                : FreezeBrush(Color.FromArgb(120, 255, 255, 255)),
            FanBackground = FreezeVerticalGradient(
                Color.FromArgb(scaleAlpha(228), sectorTop.R, sectorTop.G, sectorTop.B),
                Color.FromArgb(scaleAlpha(206), bottom.R, bottom.G, bottom.B)),
            FanHoverBackground = FreezeVerticalGradient(
                Blend(Color.FromRgb(255, 255, 255), accent, 0.72, 252),
                Color.FromArgb(248, accent.R, accent.G, accent.B)),
            FanBorder = FreezeVerticalGradient(
                Color.FromArgb(230, 255, 255, 255),
                Color.FromArgb(175, accent.R, accent.G, accent.B)),
            TextPrimary = FreezeBrush(Color.FromRgb(250, 252, 255)),
            TextSecondary = FreezeBrush(Color.FromRgb(200, 214, 236)),
            AccentBrush = FreezeBrush(accent),
            AccentColorValue = accent,
            SurfaceTopColor = top,
            SurfaceBottomColor = bottom,
            IsLight = false,
            SeasonTag = preset.SeasonTag
        };
    }

    private static Color ParseColor(string hex, Color fallback)
    {
        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color c)
            {
                return c;
            }
        }
        catch { /* fallback */ }
        return fallback;
    }

    private static Color Lighten(Color c, double amount) =>
        Blend(c, Color.FromRgb(255, 255, 255), amount, c.A);

    private static Color Blend(Color baseCol, Color tint, double amount, byte alpha)
    {
        var r = (byte)Math.Clamp((int)Math.Round(baseCol.R * (1 - amount) + tint.R * amount), 0, 255);
        var g = (byte)Math.Clamp((int)Math.Round(baseCol.G * (1 - amount) + tint.G * amount), 0, 255);
        var b = (byte)Math.Clamp((int)Math.Round(baseCol.B * (1 - amount) + tint.B * amount), 0, 255);
        return Color.FromArgb(alpha, r, g, b);
    }

    private static SolidColorBrush FreezeBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static LinearGradientBrush FreezeVerticalGradient(Color top, Color bottom)
    {
        var g = new LinearGradientBrush(top, bottom, new Point(0.5, 0.0), new Point(0.5, 1.0));
        g.Freeze();
        return g;
    }
}
