using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace TextSwitcher.Conversion;

public enum CaseMode { Uppercase, Lowercase, TitleCase, SentenceCase, ToggleCase }

public static class CaseConverter
{
    private const uint Uppercase = 0x200;
    private const uint Lowercase = 0x100;
    private const uint CharacterType1 = 1;
    private const uint CharacterType3 = 4;
    private const int Upper = 0x0001, Lower = 0x0002, Digit = 0x0004,
        Space = 0x0008, Letter = 0x0100;
    private const int WordMarks = 0x0001 | 0x0002 | 0x0004;

    public static string Convert(string text, CaseMode mode) => mode switch
    {
        CaseMode.Uppercase => Map(text, Uppercase),
        CaseMode.Lowercase => Map(text, Lowercase),
        CaseMode.TitleCase => Capitalize(text, sentences: false),
        CaseMode.SentenceCase => Capitalize(text, sentences: true),
        CaseMode.ToggleCase => Toggle(text),
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    private static string Capitalize(string text, bool sentences)
    {
        string lower = Map(text, Lowercase);
        ushort[] types = GetTypes(lower, CharacterType1);
        ushort[]? marks = sentences ? null : GetTypes(lower, CharacterType3);
        var result = new StringBuilder(lower.Length);
        bool capitalizeNext = true;
        for (int i = 0; i < lower.Length;)
        {
            int width = Width(lower, i);
            int type = TypeAt(types, i, width);
            bool capitalize;
            if (sentences)
            {
                bool ended = EndsSentence(lower, types, i);
                capitalize = !ended && capitalizeNext && (type & Letter) != 0;
                capitalizeNext = ended || (capitalizeNext && !capitalize);
            }
            else
            {
                bool inWord = (type & (Letter | Digit)) != 0 ||
                    (TypeAt(marks!, i, width) & WordMarks) != 0;
                if (!inWord && !capitalizeNext && lower[i] is ('\'' or '’') && i + width < lower.Length)
                {
                    int next = i + width;
                    inWord = (TypeAt(types, next, Width(lower, next)) & Letter) != 0;
                }
                capitalize = inWord && capitalizeNext && (type & Letter) != 0;
                capitalizeNext = !inWord;
            }

            if (capitalize)
                result.Append(Map(lower.Substring(i, width), Uppercase));
            else
                result.Append(lower, i, width);
            i += width;
        }
        return result.ToString();
    }

    private static bool EndsSentence(string text, ushort[] types, int index)
    {
        if (text[index] is not ('.' or '?' or '!' or '…'))
            return false;

        int next = index + 1;
        while (next < text.Length && text[next] is ('\'' or '"' or '’' or '”' or '»' or ')' or ']' or '}'))
            next++;

        return next == text.Length || (types[next] & Space) != 0;
    }

    private static string Toggle(string text)
    {
        ushort[] types = GetTypes(text, CharacterType1);
        string upper = Map(text, Uppercase);
        string lower = Map(text, Lowercase);
        if (upper.Length == text.Length && lower.Length == text.Length)
        {
            return string.Create(text.Length, (text, types, upper, lower), static (result, mapped) =>
            {
                for (int i = 0; i < result.Length; i++)
                {
                    result[i] = (mapped.types[i] & Upper) != 0 ? mapped.lower[i]
                        : (mapped.types[i] & Lower) != 0 ? mapped.upper[i] : mapped.text[i];
                }
            });
        }

        var output = new StringBuilder(text.Length);
        for (int start = 0; start < text.Length;)
        {
            int width = Width(text, start);
            uint mapping = Opposite(TypeAt(types, start, width));
            int end = start + width;
            while (end < text.Length)
            {
                int nextWidth = Width(text, end);
                if (Opposite(TypeAt(types, end, nextWidth)) != mapping)
                    break;
                end += nextWidth;
            }
            if (mapping == 0)
                output.Append(text, start, end - start);
            else
                output.Append(Map(text.Substring(start, end - start), mapping));
            start = end;
        }
        return output.ToString();
    }

    private static uint Opposite(int type) =>
        (type & Upper) != 0 ? Lowercase : (type & Lower) != 0 ? Uppercase : 0;

    private static int Width(string text, int index) => char.IsSurrogatePair(text, index) ? 2 : 1;

    private static int TypeAt(ushort[] types, int index, int width) =>
        width == 2 ? types[index] | types[index + 1] : types[index];

    private static ushort[] GetTypes(string text, uint type)
    {
        var result = new ushort[text.Length];
        if (text.Length != 0 && !GetStringTypeW(type, text, text.Length, result))
            throw new Win32Exception();
        return result;
    }

    private static string Map(string text, uint flags)
    {
        if (text.Length == 0)
            return string.Empty;

        int length = LCMapStringEx(null, flags, text, text.Length, null, 0, 0, 0, 0);
        if (length == 0)
            throw new Win32Exception();

        var output = new char[length];
        int written = LCMapStringEx(null, flags, text, text.Length, output, length, 0, 0, 0);
        if (written == 0)
            throw new Win32Exception();
        return new string(output, 0, written);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern int LCMapStringEx(string? locale, uint flags, string source,
        int sourceLength, [Out] char[]? destination, int destinationLength,
        nint version, nint reserved, nint sortHandle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetStringTypeW(uint type, string source, int length, [Out] ushort[] result);
}