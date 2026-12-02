using System.Globalization;
using System.Text;

namespace SpaceSearch.Core.Hotkey;

/// <summary>A keyboard shortcut that consists of modifiers and a single key.</summary>
public sealed record HotkeySpec(uint Modifiers, uint VirtualKey)
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;

    /// <summary>The default shortcut (Alt + Space).</summary>
    public static HotkeySpec Default { get; } = new(ModAlt | ModNoRepeat, 0x20);

    /// <summary>Parses a shortcut such as "Alt+Space" or "Ctrl+Shift+A".</summary>
    public static bool TryParse(string? text, out HotkeySpec spec)
    {
        spec = Default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        uint modifiers = 0;
        uint key = 0;
        var keyFound = false;

        foreach (var part in parts)
        {
            switch (part.ToLowerInvariant())
            {
                case "alt" or "option":
                    modifiers |= ModAlt;
                    continue;
                case "ctrl" or "control":
                    modifiers |= ModControl;
                    continue;
                case "shift":
                    modifiers |= ModShift;
                    continue;
                case "win" or "windows" or "meta" or "super":
                    modifiers |= ModWin;
                    continue;
            }

            var virtualKey = ParseKey(part);
            if (virtualKey == 0)
            {
                return false;
            }

            key = virtualKey;
            keyFound = true;
        }

        if (!keyFound || modifiers == 0)
        {
            return false;
        }

        spec = new HotkeySpec(modifiers | ModNoRepeat, key);
        return true;
    }

    private static uint ParseKey(string part)
    {
        switch (part.ToLowerInvariant())
        {
            case " ":
            case "space":
                return 0x20;
            case "enter":
            case "return":
                return 0x0D;
            case "tab":
                return 0x09;
            case "esc":
            case "escape":
                return 0x1B;
            case "backspace":
                return 0x08;
            case "delete":
            case "del":
                return 0x2E;
            case "home":
                return 0x24;
            case "end":
                return 0x23;
            case "pageup":
                return 0x21;
            case "pagedown":
                return 0x22;
            case "left":
                return 0x25;
            case "up":
                return 0x26;
            case "right":
                return 0x27;
            case "down":
                return 0x28;
            case "insert":
            case "ins":
                return 0x2D;
        }

        if (part.Length == 1)
        {
            var c = char.ToUpperInvariant(part[0]);
            if (c is >= 'A' and <= 'Z')
            {
                return c;
            }

            if (c is >= '0' and <= '9')
            {
                return c;
            }

            return part[0];
        }

        if (part.StartsWith('F') && part.Length > 1 && int.TryParse(part[1..], CultureInfo.InvariantCulture, out var functionKey))
        {
            if (functionKey is >= 1 and <= 24)
            {
                return (uint)(0x70 + functionKey - 1);
            }
        }

        return 0;
    }

    /// <summary>Formats the shortcut for display.</summary>
    public override string ToString()
    {
        var builder = new StringBuilder();
        if ((Modifiers & ModControl) != 0)
        {
            builder.Append("Ctrl+");
        }

        if ((Modifiers & ModAlt) != 0)
        {
            builder.Append("Alt+");
        }

        if ((Modifiers & ModShift) != 0)
        {
            builder.Append("Shift+");
        }

        if ((Modifiers & ModWin) != 0)
        {
            builder.Append("Win+");
        }

        var key = VirtualKey;
        var name = key switch
        {
            0x20 => "Space",
            0x0D => "Enter",
            0x09 => "Tab",
            0x1B => "Esc",
            0x08 => "Backspace",
            0x2E => "Delete",
            0x24 => "Home",
            0x23 => "End",
            0x21 => "PageUp",
            0x22 => "PageDown",
            0x25 => "Left",
            0x26 => "Up",
            0x27 => "Right",
            0x28 => "Down",
            >= 0x30 and <= 0x39 => ((char)key).ToString(),
            >= 0x41 and <= 0x5A => ((char)key).ToString(),
            >= 0x70 and <= 0x87 => "F" + (key - 0x70 + 1).ToString(CultureInfo.InvariantCulture),
            _ => ((char)key).ToString(),
        };

        builder.Append(name);
        return builder.ToString();
    }
}
