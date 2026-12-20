using System;
using System.Runtime.InteropServices;
using System.Text;
using TextSwitcher.Conversion;

namespace TextSwitcher.Desktop;

internal static class EditAutoReplacement
{
    private const uint AbortIfHung = 2;
    private const uint GetText = 0x000D;
    private const uint GetTextLength = 0x000E;
    private const uint GetSelection = 0x00B0;
    private const uint SetSelection = 0x00B1;
    private const uint ReplaceSelection = 0x00C2;
    private const int MaxTextLength = 16384;

    internal static bool TryReplace(WindowInput target, ReplacementRule[] rules, Func<bool> canEdit)
    {
        if (!canEdit() || !WindowInput.ModifiersReleased())
            return false;

        nint edit = target.Focus;
        var className = new StringBuilder(128);
        if (GetClassNameW(edit, className, className.Capacity) == 0 || !IsWindowUnicode(edit))
            return false;

        string name = className.ToString();
        bool richEdit = name.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("WindowsForms10.RichEdit", StringComparison.OrdinalIgnoreCase);
        if (!richEdit && !name.Equals("Edit", StringComparison.OrdinalIgnoreCase) &&
            !name.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase))
            return false;

        const int passwordOrReadOnly = 0x0020 | 0x0800;
        if ((GetWindowLongW(edit, -16) & passwordOrReadOnly) != 0 ||
            !ReadSelection(edit, out int caret, out int end) || caret != end || caret < 2)
            return false;

        if (SendNumber(edit, GetTextLength, 0, 0, AbortIfHung, 50, out nuint length) == 0 ||
            length is < 2 or > MaxTextLength)
            return false;
        var buffer = new StringBuilder((int)length + 1);
        if (SendBuffer(edit, GetText, (nuint)buffer.Capacity, buffer, AbortIfHung, 50, out _) == 0)
            return false;

        string text = buffer.ToString();
        if (richEdit)
            text = text.Replace("\r\n", "\r", StringComparison.Ordinal);
        ReplacementRule? rule = ReplacementRule.MatchBeforeSpace(text, caret, rules);
        if (rule is null || !canEdit() ||
            !ReadSelection(edit, out int currentStart, out int currentEnd) ||
            currentStart != caret || currentEnd != caret)
            return false;

        int start = caret - 1 - rule.From.Length;
        if (SendNumber(edit, SetSelection, (nuint)start, caret, AbortIfHung, 50, out _) == 0)
            return false;
        if (canEdit() && ReadSelection(edit, out currentStart, out currentEnd) &&
            currentStart == start && currentEnd == caret &&
            SendText(edit, ReplaceSelection, 1, rule.To + " ", AbortIfHung, 50, out _) != 0)
            return true;

        if (ReadSelection(edit, out currentStart, out currentEnd) &&
            currentStart == start && currentEnd == caret)
            SendNumber(edit, SetSelection, (nuint)caret, caret, AbortIfHung, 50, out _);
        return true;
    }

    private static bool ReadSelection(nint edit, out int start, out int end) =>
        SendSelection(edit, GetSelection, out start, out end, AbortIfHung, 50, out _) != 0;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(nint window, StringBuilder className, int size);

    [DllImport("user32.dll")]
    private static extern bool IsWindowUnicode(nint window);

    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", ExactSpelling = true)]
    private static extern nint SendNumber(nint window, uint message, nuint wParam,
        nint lParam, uint flags, uint timeout, out nuint result);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", ExactSpelling = true)]
    private static extern nint SendSelection(nint window, uint message, out int start,
        out int end, uint flags, uint timeout, out nuint result);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint SendBuffer(nint window, uint message, nuint wParam,
        StringBuilder text, uint flags, uint timeout, out nuint result);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint SendText(nint window, uint message, nuint wParam,
        string text, uint flags, uint timeout, out nuint result);
}