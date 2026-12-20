using System;
using System.Collections.Generic;

namespace TextSwitcher.Conversion;

public enum Direction { EnglishToRussian, RussianToEnglish, Detect }

public readonly record struct LayoutOptions(
    bool PreservePunctuation = false,
    string? CustomEnglishKeys = null,
    string? CustomRussianKeys = null,
    IReadOnlyDictionary<char, char>? SymbolRules = null);

public static class LayoutConverter
{
    private const string EnglishKeys =
        "`1234567890-=qwertyuiop[]asdfghjkl;'zxcvbnm,./\\" +
        "~!@#$%^&*()_+QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>?|";
    private const string RussianKeys =
        "ё1234567890-=йцукенгшщзхъфывапролджэячсмитьбю.\\" +
        "Ё!\"№;%:?*()_+ЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ,/";

    public static string Convert(string text, Direction direction, LayoutOptions options = default)
    {
        if (direction == Direction.Detect)
            direction = DetectDirection(text);
        if (direction is not (Direction.EnglishToRussian or Direction.RussianToEnglish))
            throw new ArgumentException("Cannot determine the keyboard layout direction.", nameof(direction));

        bool toRussian = direction == Direction.EnglishToRussian;
        string source = toRussian ? EnglishKeys : RussianKeys;
        string target = toRussian ? RussianKeys : EnglishKeys;
        string? customSource = toRussian ? options.CustomEnglishKeys : options.CustomRussianKeys;
        string? customTarget = toRussian ? options.CustomRussianKeys : options.CustomEnglishKeys;
        bool hasCustomMapping = customSource is { Length: > 0 } && customSource.Length == customTarget?.Length;

        return string.Create(text.Length, text, (result, input) =>
        {
            for (int i = 0; i < input.Length; i++)
            {
                char character = input[i];
                if (options.SymbolRules?.TryGetValue(character, out char replacement) == true)
                {
                    result[i] = replacement;
                    continue;
                }
                int customIndex = hasCustomMapping ? customSource!.IndexOf(character) : -1;
                if (customIndex >= 0)
                {
                    result[i] = customTarget![customIndex];
                    continue;
                }

                bool preserve = options.PreservePunctuation && !IsLatin(character) &&
                    !IsCyrillic(character) && character is not (>= '0' and <= '9');
                int index = preserve ? -1 : source.IndexOf(character);
                result[i] = index >= 0 ? target[index] : character;
            }
        });
    }

    public static Direction DetectDirection(string text)
    {
        int latin = 0;
        int cyrillic = 0;
        foreach (char character in text)
        {
            if (IsLatin(character)) latin++;
            if (IsCyrillic(character)) cyrillic++;
        }

        if (latin > cyrillic) return Direction.EnglishToRussian;
        if (cyrillic > latin) return Direction.RussianToEnglish;
        return Direction.Detect;
    }

    public static bool IsValidCustomMapping(string englishKeys, string russianKeys)
    {
        if (englishKeys.Length is < 1 or > 128 || englishKeys.Length != russianKeys.Length)
            return false;

        var english = new HashSet<char>();
        var russian = new HashSet<char>();
        for (int i = 0; i < englishKeys.Length; i++)
        {
            if (!english.Add(englishKeys[i]) || !russian.Add(russianKeys[i]))
                return false;
        }
        return true;
    }

    private static bool IsLatin(char value) => value is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');
    private static bool IsCyrillic(char value) => value is (>= 'а' and <= 'я') or (>= 'А' and <= 'Я') or 'ё' or 'Ё';
}
