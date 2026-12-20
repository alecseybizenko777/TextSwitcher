using System;

namespace TextSwitcher.Conversion;

internal sealed record ReplacementRule(string From, string To)
{
    internal static ReplacementRule? MatchBeforeSpace(string text, int caret, ReplacementRule[] rules)
    {
        if (caret < 2 || caret > text.Length || text[caret - 1] != ' ')
            return null;

        int end = caret - 1;
        ReplacementRule? best = null;
        foreach (ReplacementRule rule in rules)
        {
            if (rule?.From is not { Length: > 0 } from || string.IsNullOrEmpty(rule.To))
                continue;
            int start = end - from.Length;
            if (start < 0 || (start > 0 && !char.IsWhiteSpace(text[start - 1])))
                continue;
            if (from.Length <= (best?.From.Length ?? 0))
                continue;
            if (text.AsSpan(start, from.Length).Equals(from.AsSpan(), StringComparison.OrdinalIgnoreCase))
                best = rule;
        }
        return best;
    }
}