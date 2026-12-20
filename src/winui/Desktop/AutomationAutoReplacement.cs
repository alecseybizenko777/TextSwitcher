using System;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using TextSwitcher.Conversion;

namespace TextSwitcher.Desktop;

internal static class AutomationAutoReplacement
{
    internal static bool TryReplace(WindowInput target, ReplacementRule[] rules, Func<bool> canEdit)
    {
        try
        {
            if (!canEdit())
                return false;

            AutomationElement? editor = AutomationElement.FocusedElement;
            if (editor is null || !target.IsEditorProcess(editor.Current.ProcessId) ||
                !editor.Current.IsEnabled || editor.Current.IsPassword ||
                editor.TryGetCurrentPattern(ValuePattern.Pattern, out object value) &&
                ((ValuePattern)value).Current.IsReadOnly ||
                !editor.TryGetCurrentPattern(TextPattern.Pattern, out object pattern))
                return false;

            var text = (TextPattern)pattern;
            TextPatternRange[]? selection = text.GetSelection();
            if (selection is not [var caret] ||
                caret.CompareEndpoints(TextPatternRangeEndpoint.Start, caret, TextPatternRangeEndpoint.End) != 0)
                return false;

            int lookback = 0;
            foreach (ReplacementRule rule in rules)
                lookback = Math.Max(lookback, rule?.From?.Length ?? 0);
            if (lookback == 0)
                return false;

            TextPatternRange beforeCaret = caret.Clone();
            beforeCaret.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -lookback - 2);
            string suffix = beforeCaret.GetText(-1);
            ReplacementRule? match = ReplacementRule.MatchBeforeSpace(suffix, suffix.Length, rules);
            if (match is null)
                return false;

            string expected = suffix[^(match.From.Length + 1)..];
            TextPatternRange? replaced = caret.Clone();
            replaced.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -expected.Length);
            if (!string.Equals(replaced.GetText(-1), expected, StringComparison.Ordinal))
                replaced = beforeCaret.FindText(expected, backward: true, ignoreCase: false);
            if (replaced is null ||
                replaced.CompareEndpoints(TextPatternRangeEndpoint.End, caret, TextPatternRangeEndpoint.End) != 0 ||
                !string.Equals(replaced.GetText(-1), expected, StringComparison.Ordinal) ||
                replaced.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is true ||
                !CanEditFocusedElement(editor, canEdit) ||
                !SelectionMatches(text, caret))
                return false;

            // Keep the caret untouched until the entire input batch is ready.
            // One Shift+Left per simple LTR character, including the trailing space.
            if (!CanSelectByKeyboard(expected) || !canEdit())
                return false;
            return WindowInput.ReplaceBeforeCaret(expected.Length, match.To + " ");
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or ArgumentException or
            NotSupportedException or ElementNotAvailableException or UnauthorizedAccessException)
        {
            // Accessibility providers may not expose an editable caret.
            return false;
        }
    }

    private static bool CanSelectByKeyboard(string value)
    {
        foreach (char c in value)
            if (c is not (>= ' ' and <= '~' or >= 'А' and <= 'я' or 'ё' or 'Ё'))
                return false;
        return true;
    }

    private static bool CanEditFocusedElement(AutomationElement editor, Func<bool> canEdit) =>
        canEdit() && editor.Equals(AutomationElement.FocusedElement);

    private static bool SelectionMatches(TextPattern text, TextPatternRange expected) =>
        text.GetSelection() is [var current] && expected.Compare(current);
}
