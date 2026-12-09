using System.Globalization;
using System.Text;

namespace Nova.Core;

public static class Text
{
    private static readonly char[] WordSeparators = [' ', '-', '_', '.', '(', ')', '[', ']', '/', '\\', '+', ':'];

    /// <summary>Lowercase, no diacritics ("Menedżer Łączy" → "menedzer laczy").</summary>
    public static string Norm(string s)
    {
        var d = s.ToLowerInvariant().Replace('ł', 'l').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString();
    }

    /// <summary>Fuzzy match score; 0 means no match. Both arguments must already be normalized.</summary>
    public static int Score(string query, string target)
    {
        if (query.Length == 0 || target.Length == 0) return 0;
        if (target == query) return 1000;
        if (target.StartsWith(query, StringComparison.Ordinal)) return 900 - Math.Min(target.Length - query.Length, 50);

        var words = target.Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < words.Length; i++)
            if (words[i].StartsWith(query, StringComparison.Ordinal))
                return 800 - i * 10 - Math.Min(target.Length - query.Length, 50);

        if (query.Length >= 2 && words.Length >= 2)
        {
            var initials = string.Concat(words.Select(w => w[0]));
            if (initials.StartsWith(query, StringComparison.Ordinal)) return 750;
        }

        int idx = target.IndexOf(query, StringComparison.Ordinal);
        if (idx >= 0) return 600 - Math.Min(idx, 50);

        if (query.Length < 3) return 0;

        // Subsequence match ("vscode" → "visual studio code"), penalized by gaps.
        // The first letter must start a word, otherwise "spot" would match "eksplorator".
        int ti = -1;
        for (int i = 0; i < target.Length; i++)
            if (target[i] == query[0] && (i == 0 || !char.IsLetterOrDigit(target[i - 1]))) { ti = i; break; }
        if (ti < 0) return 0;
        int last = -1, gaps = 0;
        foreach (var c in query)
        {
            if (c == ' ') continue;
            int f = target.IndexOf(c, ti);
            if (f < 0) return 0;
            if (last >= 0) gaps += f - last - 1;
            last = f;
            ti = f + 1;
        }
        int score = 400 - gaps * 15;
        return score > 220 ? score : 0;
    }
}
