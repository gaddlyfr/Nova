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

    private List<AppEntry> _apps = [];
    private Dictionary<string, AppEntry> _appsByPath = new(StringComparer.OrdinalIgnoreCase);
    public int AppCount => _apps.Count;

    private const int MaxMatches = 8;

    public async Task ReloadAppsAsync()
    {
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
    }

    // ------------------------------------------------------------------ query

    public List<ResultItem> Query(string raw)
    {
        var q = raw.Trim();
        if (q.Length == 0) return Recent();

        var list = new List<ResultItem>();

        if (q.StartsWith('>'))
        {
            var cmd = q[1..].Trim();
            list.Add(cmd.Length > 0
                ? TerminalItem(cmd)
                : Info("Wpisz polecenie, np. > ipconfig", "Uruchomi się w wierszu poleceń", ""));
            return list;
        }

        var web = WebPrefixItem(q);
        if (web != null) list.Add(web);

        if (Calculator.TryEvaluate(q, out var value)) list.Add(CalcItem(value));

        var currency = CurrencyItem(q);
        if (currency != null) list.Add(currency);

        if (LooksLikeUrl(q)) list.Add(UrlItem(q));

        var nq = Text.Norm(q);
        var matches = new List<(int Score, string Title, Func<ResultItem> Make)>();

        foreach (var app in _apps)
        {
            int s = Text.Score(nq, app.NormName);
            if (s > 0)
            {
                var a = app;
                matches.Add((s + Usage.Boost(AppId(a)), a.Name, () => AppItem(a)));
            }
        }

        foreach (var cmd in Commands)
        {
            int s = cmd.Keywords.Max(k => Text.Score(nq, k));
            if (s > 0)
            {
                var c = cmd;
                matches.Add((s + Usage.Boost(c.Id), c.Title, () => CommandItem(c)));
            }
        }

        list.AddRange(matches
            .OrderByDescending(m => m.Score)
            .ThenBy(m => m.Title.Length)
            .Take(MaxMatches)
            .Select(m => m.Make()));

        list.Add(WebSearchItem("Google", "https://www.google.com/search?q={0}", q, fallback: true));
        return list;
    }

    public static bool ShouldSearchFiles(string q) => q.Trim().Length >= 3 && !q.TrimStart().StartsWith('>');

    public async Task<List<ResultItem>> SearchFilesAsync(string q, CancellationToken ct)
    {
        var paths = await FileSearch.SearchAsync(q, 6, ct);
        return paths.Select(FileItem).ToList();
    }

    private List<ResultItem> Recent()
    {
        var list = new List<ResultItem>();
        foreach (var id in Usage.Top(12))
        {
            var item = FromId(id);
            if (item != null) list.Add(item);
            if (list.Count >= 7) break;
        }
        return list;
    }

    private ResultItem? FromId(string id)
    {
        if (id.StartsWith("app:"))
            return _appsByPath.TryGetValue(id[4..], out var app) ? AppItem(app) : null;
        if (id.StartsWith("sys:"))
            return Commands.FirstOrDefault(c => c.Id == id) is { } c ? CommandItem(c) : null;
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
            Subtitle = isPath ? a.Path : a.Path.Contains('!') ? "Aplikacja ze Sklepu Microsoft" : "",
            Kind = "Aplikacja",
            Glyph = "",
            IconSource = @"shell:AppsFolder\" + a.Path,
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

    private sealed record Command(string Id, string Title, string Subtitle, string Glyph, string[] Keywords, Action Run, bool Confirm = false);

    private Command[]? _commands;
    private Command[] Commands => _commands ??= BuildCommands();

    private Command[] BuildCommands()
    {
        Command C(string id, string title, string sub, string glyph, string kw, Action run, bool confirm = false) =>
            new(id, title, sub, glyph, kw.Split('|').Append(title).Select(Text.Norm).ToArray(), run, confirm);

        return
        [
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
        Execute = c.Run,
    };

    // ---------------------------------------------------------------- helpers

    public static void ShellOpen(string target, string? args = null) =>
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true, Arguments = args ?? "" });

    public static void RevealInExplorer(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    private static void CopyToClipboard(string text)
    {
        for (int i = 0; i < 5; i++)
        {
            try { Clipboard.SetText(text); return; }
            catch { Thread.Sleep(30); } // clipboard can be briefly locked by another app
        }
    }
}
