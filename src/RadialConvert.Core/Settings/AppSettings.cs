using System.Text.Json.Serialization;

namespace RadialConvert.Core.Settings;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RadialThemeMode
{
    LiquidGlass,
    Dark,
    Light,
    Glass
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AnimationSpeedMode
{
    Smooth,
    Fast,
    Off
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FanTriggerMode
{
    HoverOrClick,
    ClickOnly
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ConflictPolicy
{
    AutoSuffix,
    Overwrite
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DragModifierKey
{
    Ctrl,
    Alt,
    Shift,
    CtrlShift
}

public sealed class AppSettings
{
    public string ThemePresetId { get; set; } = "liquid-glass";
    public RadialThemeMode Theme { get; set; } = RadialThemeMode.LiquidGlass;
    public string AccentColor { get; set; } = "#4F8CFF";

    public double InnerRadius { get; set; } = 52;
    public double RingThickness { get; set; } = 68;
    public double FanThickness { get; set; } = 64;
    public double FontSize { get; set; } = 12.5;
    public double BackgroundOpacity { get; set; } = 0.92;

    public AnimationSpeedMode AnimationSpeed { get; set; } = AnimationSpeedMode.Smooth;
    public FanTriggerMode FanTriggerMode { get; set; } = FanTriggerMode.HoverOrClick;
    public int HoverDelayMs { get; set; } = 90;

    public ConflictPolicy ConflictPolicy { get; set; } = ConflictPolicy.AutoSuffix;
    public bool AskWhereToSave { get; set; } = false;
    public double ToastDurationSeconds { get; set; } = 4.0;

    public int JpegQuality { get; set; } = 85;
    public int WebpQuality { get; set; } = 85;
    public int PdfRenderDpi { get; set; } = 200;

    public List<string> DisabledActionIds { get; set; } = [];
    public bool StartWithWindows { get; set; } = true;
    public bool HotkeyEnabled { get; set; } = true;
    public string HotkeyGesture { get; set; } = "Ctrl+Shift+C";
    public bool DragDropWheelEnabled { get; set; } = true;
    public DragModifierKey DragModifier { get; set; } = DragModifierKey.Ctrl;
    public string GitHubRepository { get; set; } = "SteelStorm-glitch/RadialConvert";
    public bool AutoCheckUpdates { get; set; } = true;

    public AppSettings Clone() => new()
    {
        ThemePresetId = ThemePresetId,
        Theme = Theme,
        AccentColor = AccentColor,
        InnerRadius = InnerRadius,
        RingThickness = RingThickness,
        FanThickness = FanThickness,
        FontSize = FontSize,
        BackgroundOpacity = BackgroundOpacity,
        AnimationSpeed = AnimationSpeed,
        FanTriggerMode = FanTriggerMode,
        HoverDelayMs = HoverDelayMs,
        ConflictPolicy = ConflictPolicy,
        AskWhereToSave = AskWhereToSave,
        ToastDurationSeconds = ToastDurationSeconds,
        JpegQuality = JpegQuality,
        WebpQuality = WebpQuality,
        PdfRenderDpi = PdfRenderDpi,
        DisabledActionIds = [.. DisabledActionIds],
        StartWithWindows = StartWithWindows,
        HotkeyEnabled = HotkeyEnabled,
        HotkeyGesture = HotkeyGesture,
        DragDropWheelEnabled = DragDropWheelEnabled,
        DragModifier = DragModifier,
        GitHubRepository = GitHubRepository,
        AutoCheckUpdates = AutoCheckUpdates
    };

    public int GetOpenAnimationDurationMs() => AnimationSpeed switch
    {
        AnimationSpeedMode.Smooth => 170,
        AnimationSpeedMode.Fast => 100,
        AnimationSpeedMode.Off => 0,
        _ => 170
    };

    public int GetFanAnimationDurationMs() => AnimationSpeed switch
    {
        AnimationSpeedMode.Smooth => 140,
        AnimationSpeedMode.Fast => 80,
        AnimationSpeedMode.Off => 0,
        _ => 140
    };

    public int GetCloseAnimationDurationMs() => AnimationSpeed switch
    {
        AnimationSpeedMode.Smooth => 95,
        AnimationSpeedMode.Fast => 60,
        AnimationSpeedMode.Off => 0,
        _ => 95
    };
}
