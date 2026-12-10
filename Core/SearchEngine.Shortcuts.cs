using System.Diagnostics;
using System.IO;

namespace Nova.Core;

/// <summary>A user-defined word: "szkola" → a website, a file / folder / program, or "> command".</summary>
public sealed class Shortcut
{
    public string Keyword { get; set; } = "";
    public string Target { get; set; } = "";
    public string Name { get; set; } = "";

    public string DisplayName => Name.Length > 0 ? Name : Keyword;

    /// <summary>Target contains {q}: text typed after the word is inserted there ("wiki kot").</summary>
    public bool TakesText => Target.Contains("{q}", StringComparison.OrdinalIgnoreCase);
}

// Custom shortcuts (Ustawienia → Skróty).
public sealed partial class SearchEngine
{
    /// <summary>"word text" for shortcuts with {q}; null when the query is not one.</summary>
    private static ResultItem? ShortcutWithText(string q)
    {
        int space = q.IndexOf(' ');
        if (space <= 0) return null;
        var word = Text.Norm(q[..space]);
        var rest = q[(space + 1)..].Trim();
        var sc = Settings.Current.Shortcuts.FirstOrDefault(s => s.TakesText && Text.Norm(s.Keyword) == word);
        if (sc == null) return null;
        if (rest.Length == 0) return null;
        return ShortcutItem(sc, rest);
    }

    private static string ShortcutId(Shortcut s) => "cut:" + Text.Norm(s.Keyword);

    private static ResultItem ShortcutItem(Shortcut s, string? text = null)
    {
        var target = s.Target.Trim();
        bool isCommand = target.StartsWith('>');
        bool isUrl = target.Contains("://");
        bool isPath = !isCommand && !isUrl && (File.Exists(target) || Directory.Exists(target));
        var title = text != null ? $"{s.DisplayName}: {text}"
            : s.TakesText ? $"{s.DisplayName} — wpisz tekst po słowie „{s.Keyword}”" : s.DisplayName;
        return new ResultItem
        {
            Id = ShortcutId(s),
            Title = title,
            Subtitle = $"{s.Keyword} → {target}",
            Kind = "Skrót",
            Glyph = isCommand ? "\uE756" : isUrl ? "\uE774" : "\uE71B",
            IconSource = isPath ? target : null,
            IconOnly = !Directory.Exists(target),
            Path = isPath ? target : null,
            TrackUsage = text == null,
            Execute = () =>
            {
                if (s.TakesText && text == null) throw new InvalidOperationException($"Wpisz tekst po słowie „{s.Keyword}”, np. {s.Keyword} coś");
                RunShortcut(target, text);
            },
        };
    }

    private static void RunShortcut(string target, string? text)
    {
        bool isCommand = target.StartsWith('>');
        if (text != null)
        {
            bool isUrl = target.Contains("://");
            target = target.Replace("{q}", isUrl ? Uri.EscapeDataString(text) : text, StringComparison.OrdinalIgnoreCase);
        }

        if (isCommand)
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/k " + target[1..].Trim())
            {
                UseShellExecute = true,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            });
            return;
        }

        // "C:\path\app.exe" --flag  → program with arguments
        if (target.StartsWith('"'))
        {
            int end = target.IndexOf('"', 1);
            if (end > 1)
            {
                ShellOpen(target[1..end], target[(end + 1)..].Trim());
                return;
            }
        }
        if (target.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase))
            ShellOpen("explorer.exe", target);
        else
            ShellOpen(target);
    }

    /// <summary>Shortcuts matching the query, scored like apps (and a bit higher — the user made them).</summary>
    private IEnumerable<(int Score, string Title, Func<ResultItem> Make)> MatchShortcuts(string nq, HashSet<string>? hidden, HashSet<string>? pinned)
    {
        foreach (var s in Settings.Current.Shortcuts)
        {
            var id = ShortcutId(s);
            if (hidden != null && hidden.Contains(id)) continue;
            int byWord = Text.Score(nq, Text.Norm(s.Keyword)), byName = Text.Score(nq, Text.Norm(s.DisplayName));
            if (byWord == 0 && byName == 0) continue;
            int score = Math.Max(byWord > 0 ? byWord + 300 : 0, byName);
            bool pin = pinned?.Contains(id) == true;
            var sc = s;
            yield return (score + Usage.Boost(id) + (pin ? 500 : 0), s.DisplayName, () => Mark(ShortcutItem(sc), pin));
        }
    }

    private static ResultItem? ShortcutFromId(string id) =>
        Settings.Current.Shortcuts.FirstOrDefault(s => ShortcutId(s) == id) is { } s ? ShortcutItem(s) : null;
}
