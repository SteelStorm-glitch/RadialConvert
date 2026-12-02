namespace RadialConvert.Core.Settings;

/// <summary>
/// Parses and formats global hotkey gestures (e.g., "Ctrl+Shift+C") into Win32 RegisterHotKey arguments.
/// </summary>
public static class HotkeyParser
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;

    public readonly record struct ParsedHotkey(uint Modifiers, uint VirtualKey, string Normalized);

    public static bool TryParse(string? gesture, out ParsedHotkey result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(gesture))
        {
            return false;
        }

        uint mods = 0;
        string? keyToken = null;

        var parts = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var rawPart in parts)
        {
            var token = rawPart.ToUpperInvariant();
            switch (token)
            {
                case "CTRL":
                case "CONTROL":
                    mods |= ModControl;
                    break;
                case "ALT":
                    mods |= ModAlt;
                    break;
                case "SHIFT":
                    mods |= ModShift;
                    break;
                case "WIN":
                    mods |= ModWin;
                    break;
                default:
                    if (keyToken is not null)
                    {
                        return false;
                    }
                    keyToken = rawPart;
                    break;
            }
        }

        if (keyToken is null || !TryParseVirtualKey(keyToken, out var vk, out var canonicalKey))
        {
            return false;
        }

        // Require at least one modifier unless it is a function key (F1..F24)
        var isFunctionKey = vk is >= 0x70 and <= 0x87;
        if (mods == 0 && !isFunctionKey)
        {
            return false;
        }

        var normalized = Format(
            (mods & ModControl) != 0,
            (mods & ModAlt) != 0,
            (mods & ModShift) != 0,
            canonicalKey);

        result = new ParsedHotkey(mods, vk, normalized);
        return true;
    }

    public static string Format(bool ctrl, bool alt, bool shift, string keyLabel)
    {
        var parts = new List<string>(4);
        if (ctrl) parts.Add("Ctrl");
        if (alt) parts.Add("Alt");
        if (shift) parts.Add("Shift");
        parts.Add(keyLabel);
        return string.Join('+', parts);
    }

    private static bool TryParseVirtualKey(string token, out uint vk, out string canonical)
    {
        vk = 0;
        canonical = "";
        var upper = token.Trim().ToUpperInvariant();

        if (upper.Length == 1 && upper[0] is >= 'A' and <= 'Z')
        {
            vk = upper[0];
            canonical = upper;
            return true;
        }

        if (upper.Length == 1 && upper[0] is >= '0' and <= '9')
        {
            vk = upper[0];
            canonical = upper;
            return true;
        }

        if (upper.Length >= 2 && upper[0] == 'F' && int.TryParse(upper[1..], out var fNum) && fNum is >= 1 and <= 24)
        {
            vk = (uint)(0x70 + (fNum - 1));
            canonical = $"F{fNum}";
            return true;
        }

        (vk, canonical) = upper switch
        {
            "SPACE" => ((uint)0x20, "Space"),
            "TAB" => ((uint)0x09, "Tab"),
            "ENTER" or "RETURN" => ((uint)0x0D, "Enter"),
            "INSERT" or "INS" => ((uint)0x2D, "Insert"),
            "DELETE" or "DEL" => ((uint)0x2E, "Delete"),
            "HOME" => ((uint)0x24, "Home"),
            "END" => ((uint)0x23, "End"),
            "PAGEUP" or "PRIOR" => ((uint)0x21, "PageUp"),
            "PAGEDOWN" or "NEXT" => ((uint)0x22, "PageDown"),
            "OEM3" or "OEMTILDE" or "`" or "~" => ((uint)0xC0, "`"),
            _ => (0u, "")
        };

        return vk != 0;
    }
}
