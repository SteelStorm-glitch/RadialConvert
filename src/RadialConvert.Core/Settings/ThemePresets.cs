namespace RadialConvert.Core.Settings;

public sealed record ThemePreset(
    string Id,
    string Name,
    RadialThemeMode BaseMode,
    string SurfaceTopHex,
    string SurfaceBottomHex,
    string AccentHex,
    double Opacity,
    bool IsLightText = true,
    string? SeasonTag = null);

public static class ThemePresets
{
    public static IReadOnlyList<ThemePreset> All { get; } =
    [
        new("liquid-glass", "Жидкое стекло", RadialThemeMode.LiquidGlass, "#30384A", "#141822", "#4F8CFF", 0.90),
        new("translucent", "Полупрозрачная", RadialThemeMode.Glass, "#4A5160", "#2F3542", "#32ADE6", 0.78),
        new("frosted", "Матовая", RadialThemeMode.Glass, "#6A7280", "#4A5260", "#E8ECF4", 0.94),
        new("spring", "Весна", RadialThemeMode.LiquidGlass, "#1F3629", "#122118", "#FF6FA8", 0.92, SeasonTag: "spring"),

        new("summer", "Лето", RadialThemeMode.LiquidGlass, "#184E7D", "#0E2D4C", "#FFB020", 0.92, SeasonTag: "summer"),
        new("autumn", "Осень", RadialThemeMode.LiquidGlass, "#482612", "#261308", "#FF7A2F", 0.92, SeasonTag: "autumn"),
        new("winter", "Зима", RadialThemeMode.LiquidGlass, "#192A44", "#0E1829", "#7EC8FF", 0.92, SeasonTag: "winter"),
        new("midnight", "Полночь", RadialThemeMode.Dark, "#0D0F14", "#06070A", "#34C759", 0.97),

        new("graphite", "Графит", RadialThemeMode.Dark, "#2B2F37", "#1C1F25", "#4F8CFF", 0.95),
        new("ocean", "Океан", RadialThemeMode.LiquidGlass, "#153657", "#0C2138", "#38BDF8", 0.93),
        new("forest", "Лес", RadialThemeMode.LiquidGlass, "#173A29", "#0E241A", "#34D399", 0.93),
        new("sunset", "Закат", RadialThemeMode.LiquidGlass, "#472316", "#2A130B", "#FB923C", 0.93),

        new("rose", "Роза", RadialThemeMode.LiquidGlass, "#3F1727", "#250C17", "#F43F5E", 0.93),
        new("lavender", "Лаванда", RadialThemeMode.LiquidGlass, "#2C184A", "#190D2E", "#A855F7", 0.93),
        new("neon", "Неон", RadialThemeMode.LiquidGlass, "#111424", "#080A14", "#22D3EE", 0.94),
        new("snow", "Снег", RadialThemeMode.Light, "#F6F8FC", "#E8EDF5", "#2563EB", 0.96, IsLightText: false),
    ];

    public static ThemePreset? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return All.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    }
}
