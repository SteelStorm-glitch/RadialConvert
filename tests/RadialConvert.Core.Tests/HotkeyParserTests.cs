using RadialConvert.Core.Settings;
using Xunit;

namespace RadialConvert.Core.Tests;

public class HotkeyParserTests
{
    [Theory]
    [InlineData("Ctrl+Shift+C", HotkeyParser.ModControl | HotkeyParser.ModShift, (uint)'C', "Ctrl+Shift+C")]
    [InlineData("alt + f9", HotkeyParser.ModAlt, 0x78u, "Alt+F9")]
    [InlineData("F10", 0u, 0x79u, "F10")]
    [InlineData("ctrl+alt+space", HotkeyParser.ModControl | HotkeyParser.ModAlt, 0x20u, "Ctrl+Alt+Space")]
    public void TryParse_ValidGestures_ReturnsExpectedValues(
        string gesture,
        uint expectedMods,
        uint expectedVk,
        string expectedNormalized)
    {
        var ok = HotkeyParser.TryParse(gesture, out var parsed);

        Assert.True(ok);
        Assert.Equal(expectedMods, parsed.Modifiers);
        Assert.Equal(expectedVk, parsed.VirtualKey);
        Assert.Equal(expectedNormalized, parsed.Normalized);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("C")]
    [InlineData("Ctrl+Shift")]
    [InlineData("Ctrl+UnknownKey")]
    public void TryParse_InvalidGestures_ReturnsFalse(string gesture)
    {
        Assert.False(HotkeyParser.TryParse(gesture, out _));
    }

    [Fact]
    public void AppSettings_Clone_PreservesHotkeyAndDragSettings()
    {
        var original = new AppSettings
        {
            HotkeyEnabled = false,
            HotkeyGesture = "Alt+K",
            DragDropWheelEnabled = false,
            DragModifier = DragModifierKey.CtrlShift
        };

        var copy = original.Clone();

        Assert.False(copy.HotkeyEnabled);
        Assert.Equal("Alt+K", copy.HotkeyGesture);
        Assert.False(copy.DragDropWheelEnabled);
        Assert.Equal(DragModifierKey.CtrlShift, copy.DragModifier);
    }
}
