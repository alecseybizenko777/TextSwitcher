using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace TextSwitcher.Desktop;

internal enum ConversionAction { Layout, Case }

internal readonly record struct Hotkey(int Modifiers, int Key, bool Enabled)
{
    internal bool IsValid => (Modifiers & ~15) == 0 && Modifiers != 0 &&
        Key is >= 0 and < 255 && !IsModifier(Key) &&
        (Key != 0 || BitOperations.PopCount((uint)Modifiers) >= 2);

    internal bool Matches(int modifiers, int key) =>
        Enabled && IsValid && Modifiers == modifiers && Key == key;

    private static bool IsModifier(int key) =>
        key is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or (>= 0xA0 and <= 0xA5);
}

internal static class HotkeyText
{
    private static readonly (string Name, int Code)[] Modifiers =
        [("Ctrl", 2), ("Alt", 1), ("Shift", 4), ("Win", 8)];

    private static readonly (string Name, int Code)[] NamedKeys =
    [
        ("Backspace", 8), ("Tab", 9), ("Enter", 13), ("Esc", 27), ("Space", 32),
        ("PageUp", 33), ("PageDown", 34), ("End", 35), ("Home", 36), ("Left", 37),
        ("Up", 38), ("Right", 39), ("Down", 40), ("Insert", 45), ("Delete", 46),
        ("Plus", 0xBB), ("Minus", 0xBD)
    ];

    internal static string Format(Hotkey hotkey)
    {
        var tokens = new List<string>(5);
        foreach (var (name, code) in Modifiers)
        {
            if ((hotkey.Modifiers & code) != 0)
                tokens.Add(name);
        }
        if (hotkey.Key != 0)
            tokens.Add(FormatKey(hotkey.Key));
        return string.Join(" + ", tokens);
    }

    internal static bool TryParse(string text, bool enabled, out Hotkey hotkey)
    {
        int modifiers = 0;
        int key = 0;
        hotkey = default;
        foreach (string token in text.Split('+', StringSplitOptions.TrimEntries))
        {
            int modifier = Lookup(Modifiers, token);
            if (modifier != 0)
            {
                if ((modifiers & modifier) != 0)
                    return false;
                modifiers |= modifier;
            }
            else
            {
                if (key != 0 || (key = ParseKey(token)) == 0)
                    return false;
            }
        }
        hotkey = new Hotkey(modifiers, key, enabled);
        return hotkey.IsValid;
    }

    private static string FormatKey(int code)
    {
        if (code is (>= 'A' and <= 'Z') or (>= '0' and <= '9'))
            return ((char)code).ToString();
        if (code is >= 0x70 and <= 0x87)
            return $"F{code - 0x6F}";
        foreach (var (name, key) in NamedKeys)
        {
            if (code == key)
                return name;
        }
        return $"VK_{code:X2}";
    }

    private static int ParseKey(string token)
    {
        if (token.Length == 1)
        {
            char letter = char.ToUpperInvariant(token[0]);
            if (letter is (>= 'A' and <= 'Z') or (>= '0' and <= '9'))
                return letter;
        }
        if (token.StartsWith("F", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(token.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int function) &&
            function is >= 1 and <= 24)
            return 0x6F + function;
        if (token.StartsWith("VK_", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(token.AsSpan(3), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code))
            return code;
        return Lookup(NamedKeys, token);
    }

    private static int Lookup((string Name, int Code)[] names, string token)
    {
        foreach (var (name, code) in names)
        {
            if (string.Equals(name, token, StringComparison.OrdinalIgnoreCase))
                return code;
        }
        return 0;
    }
}

internal sealed class HotkeyGesture(Hotkey layout, Hotkey changeCase, bool sequential)
{
    private readonly HashSet<int> held = [];
    private (ConversionAction Action, int Modifiers, int Key)? pending;
    private bool tainted;
    internal bool HasModifiers => Modifiers() != 0;

    internal ConversionAction? Update(int key, bool down)
    {
        int before = Modifiers();
        bool modifier = Modifier(key) != 0;
        if (down && !modifier && before == 0)
            return null;
        if (!(down ? held.Add(key) : held.Remove(key)))
            return null;

        int now = Modifiers();
        if (modifier && before == 0 && now != 0)
            tainted = held.Count > 1;

        if (down)
        {
            if (pending is { } candidate &&
                (modifier ? (now & ~candidate.Modifiers) != 0 : key != candidate.Key))
                pending = null;

            if (pending is null && !tainted)
            {
                int primary = modifier ? 0 : key;
                bool layoutMatches = layout.Matches(now, primary);
                bool caseMatches = changeCase.Matches(now, primary);
                if (layoutMatches != caseMatches)
                {
                    bool otherPrimaryHeld = false;
                    foreach (int pressed in held)
                        otherPrimaryHeld |= Modifier(pressed) == 0 && pressed != primary;
                    if (!otherPrimaryHeld)
                        pending = (layoutMatches ? ConversionAction.Layout : ConversionAction.Case, now, primary);
                }

                bool selectAll = sequential && key == 'A' && now == 2;
                if (!modifier && pending is null && now != 0 && !selectAll)
                    tainted = true;
            }

            if (!modifier && pending is { } chord && chord.Key != key)
                tainted = true;
        }

        if (now == 0 && pending is { } ready && (ready.Key == 0 || !held.Contains(ready.Key)))
        {
            pending = null;
            held.Clear();
            tainted = false;
            return ready.Action;
        }
        if (now == 0 && pending is null)
        {
            held.Clear();
            tainted = false;
        }
        return null;
    }

    private int Modifiers()
    {
        int result = 0;
        foreach (int key in held)
            result |= Modifier(key);
        return result;
    }

    private static int Modifier(int key) => key switch
    {
        0xA4 or 0xA5 => 1,
        0xA2 or 0xA3 => 2,
        0xA0 or 0xA1 => 4,
        0x5B or 0x5C => 8,
        _ => 0
    };
}
