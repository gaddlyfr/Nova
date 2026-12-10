using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;

namespace Nova.Core;

public sealed partial class SearchEngine(UsageStore usage, CurrencyService fx)
{
    public UsageStore Usage { get; } = usage;
    public CurrencyService Fx { get; } = fx;

    public event Action? ReloadRequested;
    public event Action? QuitRequested;
    public event Action? AppsLoaded;
    public event Action? SettingsRequested;
    public event Action<string, string>? ShortcutEditorRequested;
    public event Action<string>? ReminderEditorRequested;
    public event Action<string>? FilePreviewRequested;
    public event Action? UpdateCheckRequested;

    /// <summary>Asks the window to replace the query (e.g. "Historia schowka" → "schowek ").</summary>
    public event Action<string>? QueryRequested;

    private DateTime _lastIndexed = DateTime.MinValue;
    private bool _indexing;

    private List<AppEntry> _apps = [];
    private Dictionary<string, AppEntry> _appsByPath = new(StringComparer.OrdinalIgnoreCase);
    public int AppCount => _apps.Count;

    private const int MaxMatches = 8;

    /// <summary>Re-reads the Start menu when the list is older than the given age (new / removed programs).</summary>
    public void RefreshAppsIfStale(TimeSpan maxAge)
    {
        if (!_indexing && DateTime.Now - _lastIndexed > maxAge) _ = ReloadAppsAsync();
    }

    public async Task ReloadAppsAsync()
    {
        if (_indexing) return;
        _indexing = true;
        _lastIndexed = DateTime.Now;
        try
        {
            var apps = await AppIndex.LoadAsync();
            _apps = apps;
            _appsByPath = apps.GroupBy(a => a.Path, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            Log.Write($"Indexed {apps.Count} apps");
            AppsLoaded?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Write("App index failed: " + ex); // keep previous list
        }
        finally
        {
            _indexing = false;
        }
    }

    // ------------------------------------------------------------------ query

    public List<ResultItem> Query(string raw)
    {
        var q = raw.Trim();
        if (q.Length == 0) return Home();
        var settings = Settings.Current;

        var list = new List<ResultItem>();

        if (q.StartsWith('>'))
        {
            var cmd = q[1..].Trim();
            list.Add(cmd.Length > 0
                ? TerminalItem(cmd)
                : Info("Wpisz polecenie, np. > ipconfig", "Uruchomi się w wierszu poleceń", ""));
            return list;
        }

        var scoped = SearchScope(q, out var filter);
        if (scoped == "plik") return [];
        if (scoped == "okna") return WindowItems(filter);
        if (scoped == "apka")
        {
            var hiddenApps = settings.Hidden.Select(h => h.Id).ToHashSet();
            var pinnedApps = settings.Pinned.Select(h => h.Id).ToHashSet();
            return Match(Text.Norm(filter), MaxMatches, hiddenApps, pinnedApps, settings, appsOnly: true);
        }

        var normalized = Text.Norm(q);
        if (normalized is "plik" or "apka" or "okna" &&
            settings.Shortcuts.FirstOrDefault(s => Text.Norm(s.Keyword) == normalized) is { } exact &&
            !settings.IsHidden(ShortcutId(exact)))
            return [Mark(ShortcutItem(exact), settings.IsPinned(ShortcutId(exact)))];

        var custom = ShortcutWithText(q);
        bool hasScopedShortcut = Text.Norm(q.Split(' ', 2)[0]) is "plik" or "apka" or "okna" && custom != null;
        var special = hasScopedShortcut ? null : SpecialQuery(q);
        if (special != null) return special;
        if (custom != null) list.Add(custom);


        var web = WebPrefixItem(q);
        if (web != null) list.Add(web);

        if (settings.ShowCalculator && Calculator.TryEvaluate(q, out var value)) list.Add(CalcItem(value));

        var currency = settings.ShowCurrency ? CurrencyItem(q) : null;
        if (currency != null) list.Add(currency);

        if (settings.ShowUnits && Units.TryConvert(q, out var conv) && conv != null) list.Add(UnitItem(conv));

        if (LooksLikeUrl(q)) list.Add(UrlItem(q));

        var hidden = settings.Hidden.Select(h => h.Id).ToHashSet();
        var pinned = settings.Pinned.Select(h => h.Id).ToHashSet();
        list.AddRange(Match(Text.Norm(q), MaxMatches, hidden, pinned, settings));

        if (settings.ShowWebFallback)
            list.Add(WebSearchItem("Google", "https://www.google.com/search?q={0}", q, fallback: true));
        return list;
    }

    /// <summary>Apps and commands matching the (normalized) query, best first.</summary>
    private List<ResultItem> Match(string nq, int max, HashSet<string>? hidden, HashSet<string>? pinned, Settings? settings, bool appsOnly = false)
    {
        var matches = new List<(int Score, string Title, Func<ResultItem> Make)>();

        foreach (var app in _apps)
        {
            var id = AppId(app);
            if (hidden != null && hidden.Contains(id)) continue;
            if (settings != null && settings.IsExcludedByWords(app.NormName)) continue;
            int s = nq.Length == 0 ? 1 : Text.Score(nq, app.NormName);
            if (s > 0)
            {
                var a = app;
                bool pin = pinned?.Contains(id) == true;
                matches.Add((s + Usage.Boost(id) + (pin ? 500 : 0), a.Name, () => Mark(AppItem(a), pin)));
            }
        }

        if (!appsOnly)
        {
            matches.AddRange(MatchCommands(nq, hidden, pinned));
            matches.AddRange(MatchShortcuts(nq, hidden, pinned));

            if (settings is { ShowWindows: true })
            {
                foreach (var w in _windows)
                {
                    int s = Text.Score(nq, w.NormText);
                    if (s > 0) matches.Add((s - 60, w.Title, () => WindowItem(w)));
                }
            }
        }

        return matches
            .OrderByDescending(m => m.Score)
            .ThenBy(m => m.Title.Length)
            .Take(max)
            .Select(m => m.Make())
            .ToList();
    }

    private IEnumerable<(int Score, string Title, Func<ResultItem> Make)> MatchCommands(
        string nq, HashSet<string>? hidden, HashSet<string>? pinned)
    {
        foreach (var cmd in Commands)
        {
            if (hidden != null && hidden.Contains(cmd.Id)) continue;
            int s = cmd.Keywords.Max(k => Text.Score(nq, k));
            if (s > 0)
            {
                var c = cmd;
                bool pin = pinned?.Contains(c.Id) == true;
                yield return (s + c.Bonus + Usage.Boost(c.Id) + (pin ? 500 : 0), c.Title, () => Mark(CommandItem(c), pin));
            }
        }
    }

    private static ResultItem Mark(ResultItem item, bool pinned)
    {
        item.Pinned = pinned;
        return item;
    }

    /// <summary>Apps and commands for the "add" boxes in settings (ignores pins and exclusions).</summary>
    public List<ResultItem> Candidates(string q)
    {
        var nq = Text.Norm(q.Trim());
        return nq.Length == 0 ? [] : Match(nq, 8, null, null, null);
    }

    internal static string? SearchScope(string query, out string filter)
    {
        query = query.Trim();
        int separator = query.IndexOf(' ');
        string prefix = Text.Norm(separator < 0 ? query : query[..separator]);
        filter = separator < 0 ? "" : query[(separator + 1)..].Trim();
        if (prefix is not ("apka" or "plik" or "okna")) return null;
        return Settings.Current.Shortcuts.Any(s => Text.Norm(s.Keyword) == prefix) ? null : prefix;
    }

    public static bool ShouldSearchFiles(string q) =>
        SearchScope(q, out var filter) switch
        {
            "plik" => filter.Length >= 3,
            "apka" or "okna" => false,
            _ when Text.Norm(q.Trim()).StartsWith("ostatnie pliki ", StringComparison.Ordinal) ||
                Text.Norm(q.Trim()) == "ostatnie pliki" => false,
            _ => Settings.Current.ShowFiles && q.Trim().Length >= 3 && !q.TrimStart().StartsWith('>'),
        };

    public async Task<List<ResultItem>> SearchFilesAsync(string q, CancellationToken ct)
    {
        var settings = Settings.Current;
        if (SearchScope(q, out var filter) == "plik") q = filter;
        var paths = await FileSearch.SearchAsync(q, 12, ct);
        return paths
            .Where(p => !settings.IsHidden("file:" + p)
                        && !settings.IsInExcludedFolder(p)
                        && !settings.IsExcludedByWords(Text.Norm(Path.GetFileName(p))))
            .Take(6)
            .Select(p => Mark(FileItem(p), settings.IsPinned("file:" + p)))
            .ToList();
    }

    /// <summary>Empty query: pinned items first, then recently used.</summary>
    private List<ResultItem> Home()
    {
        var settings = Settings.Current;
        var list = new List<ResultItem>();
        if (Updates.Available is { } newer) list.Add(UpdateItem(newer));
        foreach (var p in settings.Pinned)
        {
            var item = FromId(p.Id);
            if (item != null) list.Add(Mark(item, true));
        }

        if (!settings.ShowRecent) return list;
        int recent = 0;
        foreach (var id in Usage.Top(30))
        {
            if (settings.IsPinned(id) || settings.IsHidden(id)) continue;
            var item = FromId(id);
            if (item == null || settings.IsExcludedByWords(Text.Norm(item.Title))) continue;
            list.Add(item);
            if (++recent >= 7) break;
        }
        return list;
    }

    /// <summary>Row for a saved pin / exclusion in settings — also when the target no longer exists.</summary>
    public ResultItem Describe(SavedItem saved) =>
        FromId(saved.Id) ?? new ResultItem
        {
            Id = saved.Id,
            Title = saved.Title,
            Subtitle = "Niedostępne (odinstalowane lub usunięte)",
            Glyph = "",
            Execute = () => { },
        };

    public ResultItem? FromId(string id)
    {
        if (id.StartsWith("app:"))
            return _appsByPath.TryGetValue(id[4..], out var app) ? AppItem(app) : null;
        if (id.StartsWith("sys:"))
            return Commands.FirstOrDefault(c => c.Id == id) is { } c ? CommandItem(c) : null;
        if (id.StartsWith("cut:")) return ShortcutFromId(id);
        if (id.StartsWith("file:"))
        {
            var p = id[5..];
            return File.Exists(p) || Directory.Exists(p) ? FileItem(p) : null;
        }
        return null;
    }

    // ------------------------------------------------------------------ items

    private static string AppId(AppEntry a) => "app:" + a.Path;

    private static ResultItem AppItem(AppEntry a)
    {
        var isPath = a.Path.Length > 2 && a.Path[1] == ':';
        return new ResultItem
        {
            Id = AppId(a),
            Title = a.Name,
            Subtitle = !Settings.Current.ShowAppPaths ? ""
                : isPath ? a.Path : a.Path.Contains('!') ? "Aplikacja ze Sklepu Microsoft" : "",
            Kind = "Aplikacja",
            Glyph = "",
            IconSource = @"shell:AppsFolder\" + a.Path,
            Path = isPath ? a.Path : null,
            Execute = () => ShellOpen("explorer.exe", $"shell:AppsFolder\\{a.Path}"),
            OpenLocation = isPath && File.Exists(a.Path) ? () => RevealInExplorer(a.Path) : null,
        };
    }

    private static ResultItem FileItem(string path)
    {
        bool dir = Directory.Exists(path);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var parent = Path.GetDirectoryName(path) ?? "";
        if (parent.StartsWith(home, StringComparison.OrdinalIgnoreCase)) parent = "~" + parent[home.Length..];
        return new ResultItem
        {
            Id = "file:" + path,
            Title = Path.GetFileName(path),
            Subtitle = parent,
            Kind = dir ? "Folder" : "Plik",
            Glyph = dir ? "" : "",
            IconSource = path,
            IconOnly = false,
            Path = path,
            Execute = () => ShellOpen(path),
            OpenLocation = () => RevealInExplorer(path),
        };
    }

    private static ResultItem CalcItem(double value)
    {
        var shown = Calculator.Format(value, grouping: true);
        var copy = Calculator.Format(value, grouping: false);
        return new ResultItem
        {
            Id = "calc",
            Title = "= " + shown,
            Subtitle = "Enter kopiuje wynik do schowka",
            Kind = "Kalkulator",
            CopyText = copy,
            Glyph = "",
            TrackUsage = false,
            Execute = () => CopyToClipboard(copy),
        };
    }

    [GeneratedRegex(@"^([\d\s.,]+)\s*([a-z]{3})(?:\s*(?:to|na|w|in|->|=|>)\s*|\s+)?([a-z]{3})?$", RegexOptions.IgnoreCase)]
    private static partial Regex CurrencyRegex();

    private ResultItem? CurrencyItem(string q)
    {
        var s = q.ToLowerInvariant().Replace("zł", "pln").Replace("$", "usd").Replace("€", "eur").Replace("£", "gbp");
        var m = CurrencyRegex().Match(s);
        if (!m.Success) return null;

        var from = m.Groups[2].Value.ToUpperInvariant();
        var to = m.Groups[3].Success ? m.Groups[3].Value.ToUpperInvariant() : (from == "PLN" ? "EUR" : "PLN");
        if (!Fx.IsKnown(from) || !Fx.IsKnown(to))
        {
            if (!Fx.Loaded && from.Length == 3)
                return Info("Ładowanie kursów NBP…", "Spróbuj za chwilę", "");
            return null;
        }

        var rawAmount = m.Groups[1].Value.Replace(" ", "");
        if (rawAmount.Contains('.') && rawAmount.Contains(',')) rawAmount = rawAmount.Replace(",", "");
        else rawAmount = rawAmount.Replace(',', '.');
        if (!double.TryParse(rawAmount, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount)) return null;
        if (!Fx.TryConvert(amount, from, to, out var result)) return null;

        var culture = CultureInfo.CurrentCulture;
        var copy = Math.Round(result, 2).ToString("0.00", culture);
        return new ResultItem
        {
            Id = "fx",
            Title = $"{amount.ToString("#,0.##", culture)} {from} = {result.ToString("#,0.00", culture)} {to}",
            Subtitle = $"Kurs średni NBP z {Fx.Date} · Enter kopiuje",
            Kind = "Waluty",
            CopyText = copy,
            Glyph = "",
            TrackUsage = false,
            Execute = () => CopyToClipboard(copy),
        };
    }

    private static readonly string[] CommonTlds =
        ["com", "pl", "org", "net", "io", "dev", "app", "gg", "eu", "me", "tv", "ai", "co", "edu", "gov", "info", "xyz", "de", "uk"];

    [GeneratedRegex(@"^(https?://)?(www\.)?[\w-]+(\.[\w-]+)*\.([a-z]{2,})(:\d+)?(/\S*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex UrlRegex();

    private static bool LooksLikeUrl(string q)
    {
        if (q.Contains(' ')) return false;
        if (q.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || q.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return true;
        var m = UrlRegex().Match(q);
        return m.Success && CommonTlds.Contains(m.Groups[4].Value.ToLowerInvariant());
    }

    private static ResultItem UrlItem(string q)
    {
        var url = q.Contains("://") ? q : "https://" + q;
        return new ResultItem
        {
            Id = "url",
            Title = "Otwórz " + q,
            Subtitle = url,
            Kind = "Sieć",
            Glyph = "",
            TrackUsage = false,
            Execute = () => ShellOpen(url),
        };
    }

    private static readonly (string Prefix, string Name, string Url)[] WebPrefixes =
    [
        ("g", "Google", "https://www.google.com/search?q={0}"),
        ("yt", "YouTube", "https://www.youtube.com/results?search_query={0}"),
        ("gh", "GitHub", "https://github.com/search?q={0}"),
        ("w", "Wikipedia", "https://pl.wikipedia.org/w/index.php?search={0}"),
        ("tl", "Tłumacz Google", "https://translate.google.com/?sl=auto&tl=pl&text={0}"),
        ("mapa", "Mapy Google", "https://www.google.com/maps/search/{0}"),
    ];

    private static ResultItem? WebPrefixItem(string q)
    {
        int space = q.IndexOf(' ');
        if (space <= 0) return null;
        var prefix = q[..space].ToLowerInvariant();
        var rest = q[(space + 1)..].Trim();
        if (rest.Length == 0) return null;
        foreach (var (p, name, url) in WebPrefixes)
            if (p == prefix) return WebSearchItem(name, url, rest, fallback: false);
        return null;
    }

    private static ResultItem WebSearchItem(string engine, string urlFormat, string term, bool fallback) => new()
    {
        Id = "web",
        Title = $"Szukaj „{term}” w: {engine}",
        Subtitle = fallback ? "Tip: g, yt, gh, w, tl, mapa + spacja — szukaj od razu w danym serwisie" : "",
        Kind = "Sieć",
        Glyph = "",
        TrackUsage = false,
        IsFallback = fallback,
        Execute = () => ShellOpen(string.Format(urlFormat, Uri.EscapeDataString(term))),
    };

    private static ResultItem TerminalItem(string cmd) => new()
    {
        Id = "term",
        Title = cmd,
        Subtitle = "Uruchom w wierszu poleceń",
        Kind = "Terminal",
        Glyph = "",
        TrackUsage = false,
        Execute = () => Process.Start(new ProcessStartInfo("cmd.exe", "/k " + cmd)
        {
            UseShellExecute = true,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        }),
    };

    private static ResultItem Info(string title, string subtitle, string glyph) => new()
    {
        Id = "info",
        Title = title,
        Subtitle = subtitle,
        Glyph = glyph,
        TrackUsage = false,
        Execute = () => { },
    };

    // --------------------------------------------------------------- commands

    private sealed record Command(string Id, string Title, string Subtitle, string Glyph, string[] Keywords, Action Run,
        bool Confirm = false, int Bonus = 0, string? Fill = null);

    private Command[]? _commands;
    private Command[] Commands => _commands ??= BuildCommands();

    private Command[] BuildCommands()
    {
        Command C(string id, string title, string sub, string glyph, string kw, Action run, bool confirm = false, int bonus = 0) =>
            new(id, title, sub, glyph, kw.Split('|').Append(title).Select(Text.Norm).ToArray(), run, confirm, bonus);

        // Opens a "mode" by filling the search box (keeps the launcher open).
        Command F(string id, string title, string sub, string glyph, string kw, string fill) =>
            new(id, title, sub, glyph, kw.Split('|').Append(title).Select(Text.Norm).ToArray(),
                () => QueryRequested?.Invoke(fill), Bonus: 100, Fill: fill);

        return
        [
            // "settings" / "ustawienia" should open Nova's own settings first.
            C("sys:nova-settings", "Ustawienia Nova", "Motyw, przypięte, wyjątki, skrót klawiszowy", "",
                "settings|ustawienia|ustawienia nova|nova|motyw|motywy|theme|wyglad|kolory|przypiete|wyjatki|preferencje",
                () => SettingsRequested?.Invoke(), bonus: 400),
            C("sys:color-picker", "Próbnik koloru", "Kliknij piksel, aby skopiować HEX · Esc anuluje", "",
                "kolor|próbnik koloru|color picker", ColorPicker.Show, bonus: 500),
            C("sys:lock", "Zablokuj komputer", "Ekran blokady", "", "zablokuj|lock|blokada", () => Native.LockWorkStation()),
            C("sys:sleep", "Uśpij", "Tryb uśpienia", "", "uspij|sleep|uspienie", () => Native.SetSuspendState(false, false, false)),
            C("sys:shutdown", "Wyłącz komputer", "Zamyka system", "", "wylacz|shutdown|zamknij system|power off",
                () => ShellOpen("shutdown.exe", "/s /t 0"), confirm: true),
            C("sys:restart", "Uruchom ponownie", "Restart systemu", "", "restart|reboot|uruchom ponownie",
                () => ShellOpen("shutdown.exe", "/r /t 0"), confirm: true),
            C("sys:logoff", "Wyloguj się", "Zamyka sesję użytkownika", "", "wyloguj|logout|sign out|log off",
                () => ShellOpen("shutdown.exe", "/l"), confirm: true),
            C("sys:recycle", "Opróżnij kosz", "Windows zapyta o potwierdzenie", "", "kosz|oproznij kosz|empty recycle bin|trash",
                () => Native.SHEmptyRecycleBin(IntPtr.Zero, null, 0)),
            C("sys:settings", "Ustawienia Windows", "ms-settings:", "", "ustawienia|settings|opcje", () => ShellOpen("ms-settings:")),
            C("sys:taskmgr", "Menedżer zadań", "Procesy i wydajność", "", "menedzer zadan|task manager|taskmgr|procesy",
                () => ShellOpen("taskmgr.exe")),
            C("sys:wifi", "Ustawienia Wi-Fi", "ms-settings:network-wifi", "", "wifi|wi-fi|siec|internet",
                () => ShellOpen("ms-settings:network-wifi")),
            C("sys:bluetooth", "Ustawienia Bluetooth", "ms-settings:bluetooth", "", "bluetooth|sluchawki",
                () => ShellOpen("ms-settings:bluetooth")),
            C("sys:display", "Ustawienia ekranu", "ms-settings:display", "", "ekran|monitor|display|rozdzielczosc",
                () => ShellOpen("ms-settings:display")),
            C("sys:sound", "Ustawienia dźwięku", "ms-settings:sound", "", "dzwiek|sound|audio|glosnosc",
                () => ShellOpen("ms-settings:sound")),
            C("sys:wl-reload", "Nova: odśwież listę aplikacji", "", "", "odswiez|reload|reindex",
                () => ReloadRequested?.Invoke()),
            F("sys:recent-files", "Ostatnie pliki Windows", "Wpisz fragment nazwy lub format, np. pdf", "",
                "ostatnie pliki|recent files", "ostatnie pliki "),
            F("sys:clip", "Historia schowka", "Filtruj tekst, np. clip faktura", "",
                "schowek|clip|clipboard|historia schowka|wklej|paste", "schowek "),
            F("sys:emoji", "Emoji i symbole", "Wpisz dwukropek, np. :serce, :ok, :strzalka", "", "emoji|emotki|symbole|symbol|znaki", ":"),
            F("sys:windows", "Przełącz okno", "Otwarte okna · wpisz: okna", "", "okna|okno|przelacz|switch|windows|alt tab", "okna "),
            F("sys:notes", "Notatki", "notatka <tekst> zapisuje · notatki — lista", "", "notatki|notatka|notes|note", "notatki "),
            F("sys:reminders", "Przypomnienia", "przypomnij 15m wyjmij pranie · timer 5m", "",
                "przypomnienia|przypomnij|remind|reminders|timer|minutnik|alarm", "przypomnij "),
            C("sys:update", "Nova: sprawdź aktualizacje", $"Wersja {Updates.CurrentLabel}", "", "aktualizacje|aktualizacja|update|wersja|version",
                () => UpdateCheckRequested?.Invoke()),
            C("sys:wl-quit", "Nova: zakończ", "Zamyka launcher", "", "zakoncz|quit|exit Nova",
                () => QuitRequested?.Invoke()),
        ];
    }

    private ResultItem CommandItem(Command c) => new()
    {
        Id = c.Id,
        Title = c.Title,
        Subtitle = c.Id == "sys:wl-reload" ? $"Zindeksowano {AppCount} aplikacji" : c.Subtitle,
        Kind = "System",
        Glyph = c.Glyph,
        RequiresConfirm = c.Confirm,
        KeepOpen = c.Fill != null,
        Execute = c.Run,
    };

    // ---------------------------------------------------------------- helpers

    public static void ShellOpen(string target, string? args = null) =>
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true, Arguments = args ?? "" });

    public static void RevealInExplorer(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    private static void CopyToClipboard(string text) => Paster.Copy(text);
}
