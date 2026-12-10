using System.Diagnostics;
using System.IO;

namespace Nova.Core;

// Clipboard history, emoji, units, notes, reminders, window switcher, updates and the Tab action panel.
public sealed partial class SearchEngine
{
    private List<OpenWindow> _windows = [];

    /// <summary>Captures open windows (called each time the launcher opens).</summary>
    public void SnapshotWindows()
    {
        if (!Settings.Current.ShowWindows) { _windows = []; return; }
        try { _windows = WindowList.Snapshot(); }
        catch (Exception ex) { Log.Write("Window list failed: " + ex.Message); _windows = []; }
    }

    private static readonly string[] ClipWords = ["schowek", "clip", "clipboard"];
    private static readonly string[] NoteWords = ["notatka", "note", "zanotuj"];
    private static readonly string[] NotesWords = ["notatki", "notes"];
    private static readonly string[] RemindWords = ["przypomnij", "remind", "przypomnienie"];
    private static readonly string[] TimerWords = ["timer", "minutnik"];
    private static readonly string[] RemindersWords = ["przypomnienia", "reminders"];
    private static readonly string[] WindowWords = ["okna", "okno", "switch"];

    /// <summary>Splits "word rest"; returns the rest when the first word is one of <paramref name="words"/>.</summary>
    private static string? Keyword(string q, string[] words)
    {
        int space = q.IndexOf(' ');
        var first = Text.Norm(space < 0 ? q : q[..space]);
        if (!words.Contains(first)) return null;
        return space < 0 ? "" : q[(space + 1)..].Trim();
    }

    /// <summary>Queries that take over the whole list (":emoji", "schowek", "notatki", "przypomnij …", "okna").</summary>
    private List<ResultItem>? SpecialQuery(string q)
    {
        if (q.StartsWith(':') && !q.StartsWith("::") && !char.IsDigit(q.Length > 1 ? q[1] : 'x'))
            return Emoji.Search(q[1..], 40).Select(EmojiItem).DefaultIfEmpty(Info("Nie ma takiego emoji", "Spróbuj po polsku lub angielsku, np. :serce, :heart, :ok", "")).ToList();

        if (Keyword(q, ClipWords) is { } clipFilter) return ClipboardItems(clipFilter);
        var normalized = Text.Norm(q);
        const string recentFiles = "ostatnie pliki";
        if (normalized == recentFiles || normalized.StartsWith(recentFiles + " ", StringComparison.Ordinal))
            return RecentFileItems(normalized[recentFiles.Length..].Trim());
        if (Keyword(q, NotesWords) is { } notesFilter) return NoteItems(notesFilter);
        if (Keyword(q, NoteWords) is { } noteText)
        {
            if (noteText.Length == 0) return [Info("Wpisz treść notatki", "np. notatka kupić mleko · lista: notatki", ""), .. NoteItems("").Take(6)];
            return
            [
                new ResultItem
                {
                    Id = "note-new", Title = "Zapisz notatkę: " + noteText, Subtitle = "Enter zapisuje · lista: notatki",
                    Kind = "Notatka", Glyph = "", TrackUsage = false, Execute = () => Notes.Add(noteText),
                },
            ];
        }
        if (Keyword(q, RemindersWords) is { }) return ReminderItems();
        if (Keyword(q, TimerWords) is { } timer) return ReminderQuery(timer, isTimer: true);
        if (Keyword(q, RemindWords) is { } remind) return ReminderQuery(remind, isTimer: false);
        if (Settings.Current.ShowWindows && Keyword(q, WindowWords) is { } winFilter) return WindowItems(winFilter);
        return null;
    }

    // ----------------------------------------------------------- clipboard

    private static List<ResultItem> ClipboardItems(string filter)
    {
        if (!Settings.Current.ClipboardHistory)
            return [Info("Historia schowka jest wyłączona", "Włączysz ją w ustawieniach → Ogólne", "")];
        var nf = Text.Norm(filter);
        var items = ClipboardHistory.Items
            .Where(e => nf.Length == 0 || Text.Norm(e.Text).Contains(nf))
            .Select((e, i) => ClipItem(e, i))
            .ToList();
        if (items.Count == 0)
            return [Info(nf.Length == 0 ? "Historia schowka jest pusta" : "Nic nie pasuje",
                "Skopiuj tekst (Ctrl+C) — pojawi się tutaj. Historia jest tylko w pamięci.", "")];
        return items;
    }

    private static List<ResultItem> RecentFileItems(string filter)
    {
        var settings = Settings.Current;
        var terms = filter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var items = RecentWindowsFiles.Get()
            .Where(path => File.Exists(path) &&
                !settings.IsHidden("file:" + path) &&
                !settings.IsInExcludedFolder(path) &&
                !settings.IsExcludedByWords(Text.Norm(Path.GetFileName(path))))
            .Where(path =>
            {
                string name = Text.Norm(Path.GetFileName(path));
                return terms.All(term => name.Contains(term, StringComparison.Ordinal));
            })
            .Take(15)
            .Select(path => Mark(FileItem(path), settings.IsPinned("file:" + path)))
            .ToList();

        return items.Count > 0 ? items : [Info("Brak pasujących ostatnich plików",
            "Nova korzysta z historii ostatnich plików Windows.", "")];
    }

    private static ResultItem ClipItem(ClipEntry e, int index)
    {
        var oneLine = string.Join(" ⏎ ", e.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (oneLine.Length > 140) oneLine = oneLine[..140] + "…";
        int lines = e.Text.Count(c => c == '\n') + 1;
        return new ResultItem
        {
            Id = "clip:" + index,
            Title = oneLine,
            Subtitle = $"{Ago(e.Time)} · {e.Text.Length} znaków{(lines > 1 ? $" · {lines} linii" : "")} · Enter wkleja",
            Kind = "Schowek",
            Glyph = "",
            TrackUsage = false,
            CopyText = e.Text,
            Execute = () => Paster.Paste(e.Text),
        };
    }

    private static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        if (d.TotalSeconds < 60) return "przed chwilą";
        if (d.TotalMinutes < 60) return $"{(int)d.TotalMinutes} min temu";
        if (d.TotalHours < 24) return $"{(int)d.TotalHours} h temu";
        return t.ToString("d MMM HH:mm");
    }

    // --------------------------------------------------------------- emoji

    private static ResultItem EmojiItem(Emoji.Entry e) => new()
    {
        Id = "emoji:" + e.Char,
        Title = e.Name,
        Subtitle = "Enter wkleja · Tab: kopiuj",
        Kind = e.Char.Length <= 1 || char.IsAscii(e.Char[0]) || e.Char[0] < 0x2600 ? "Symbol" : "Emoji",
        Emoji = e.Char,
        TrackUsage = false,
        CopyText = e.Char,
        Execute = () => Paster.Paste(e.Char),
    };

    // --------------------------------------------------------------- units

    private static ResultItem UnitItem(Units.Conversion c) => new()
    {
        Id = "unit",
        Title = c.Title,
        Subtitle = $"Jednostki · {c.Category} · Enter kopiuje",
        Kind = "Jednostki",
        Glyph = "",
        TrackUsage = false,
        CopyText = c.Copy,
        Execute = () => Paster.Copy(c.Copy),
    };

    // --------------------------------------------------------------- notes

    private static List<ResultItem> NoteItems(string filter)
    {
        var nf = Text.Norm(filter);
        var notes = Notes.All.Where(n => nf.Length == 0 || Text.Norm(n.Text).Contains(nf)).ToList();
        if (notes.Count == 0)
            return [Info(nf.Length == 0 ? "Brak notatek" : "Nic nie pasuje", "Dodasz: notatka <tekst>", "")];
        return notes.Select(n => new ResultItem
        {
            Id = "note:" + n.Id,
            Title = n.Text,
            Subtitle = $"{n.Created:d MMM yyyy, HH:mm} · Enter kopiuje · Tab: usuń",
            Kind = "Notatka",
            Glyph = "",
            TrackUsage = false,
            CopyText = n.Text,
            Execute = () => Paster.Copy(n.Text),
        }).ToList();
    }

    // ----------------------------------------------------------- reminders

    private static List<ResultItem> ReminderQuery(string rest, bool isTimer)
    {
        if (Reminders.TryParse(rest, out var due, out var text))
        {
            if (text.Length == 0) text = isTimer ? $"Minutnik: {rest.Trim()}" : "Przypomnienie";
            var t = text;
            return
            [
                new ResultItem
                {
                    Id = "rem-new",
                    Title = $"{(isTimer ? "Minutnik" : "Przypomnij")} {Reminders.Describe(due)}" + (isTimer ? "" : $": {t}"),
                    Subtitle = "Enter ustawia · powiadomienie pojawi się przy ikonie w zasobniku",
                    Kind = "Przypomnienie",
                    Glyph = "",
                    TrackUsage = false,
                    Execute = () => Reminders.Add(due, t),
                },
            ];
        }
        var hint = isTimer
            ? Info("timer 5m · timer 1h30m · timer 45s", "Minutnik — powiadomienie po upływie czasu", "")
            : Info("przypomnij 15m wyjmij pranie", "Albo: przypomnij 18:30 trening · przypomnij za 2 h zadzwoń", "");
        return [hint, .. ReminderItems().Where(r => r.Id.StartsWith("rem:"))];
    }

    private static List<ResultItem> ReminderItems()
    {
        var pending = Reminders.Pending;
        if (pending.Count == 0)
            return [Info("Brak przypomnień", "Ustawisz: przypomnij 15m wyjmij pranie · timer 5m", "")];
        return pending.Select(r => new ResultItem
        {
            Id = "rem:" + r.Id,
            Title = r.Text,
            Subtitle = Reminders.Describe(r.Due) + " · Enter anuluje",
            Kind = "Przypomnienie",
            Glyph = "",
            TrackUsage = false,
            RequiresConfirm = true,
            Execute = () => Reminders.Cancel(r.Id),
        }).ToList();
    }

    // ------------------------------------------------------------- windows

    private List<ResultItem> WindowItems(string filter)
    {
        var nf = Text.Norm(filter);
        var list = _windows
            .Select(w => (w, Score: nf.Length == 0 ? 1 : Text.Score(nf, w.NormText)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Select(x => WindowItem(x.w))
            .ToList();
        return list.Count > 0 ? list : [Info("Brak pasujących okien", "Okna z innych pulpitów wirtualnych nie są pokazywane", "")];
    }

    private static ResultItem WindowItem(OpenWindow w) => new()
    {
        Id = "win:" + w.Hwnd,
        Title = w.Title,
        Subtitle = w.ProcessName.Length > 0 ? w.ProcessName + " · otwarte okno" : "Otwarte okno",
        Kind = "Okno",
        Glyph = "",
        IconSource = w.ExePath,
        Hwnd = w.Hwnd,
        TrackUsage = false,
        Execute = () => WindowList.Activate(w.Hwnd),
    };

    // ------------------------------------------------------------- updates

    private static ResultItem UpdateItem(string version) => new()
    {
        Id = "update",
        Title = $"Dostępna aktualizacja: Nova {version}",
        Subtitle = $"Masz {Updates.CurrentLabel} · Enter otwiera stronę wydania",
        Kind = "Aktualizacja",
        Glyph = "",
        TrackUsage = false,
        Execute = () => ShellOpen(Updates.AvailableUrl),
    };

    // ------------------------------------------------------------- actions

    /// <summary>Everything that can be done with a result (Tab / Ctrl+K). The first entry is the default (Enter).</summary>
    public List<ResultItem> ActionsFor(ResultItem item)
    {
        var list = new List<ResultItem>();
        void Add(string title, string glyph, string hint, Action run, bool keepOpen = false, bool confirm = false) =>
            list.Add(new ResultItem
            {
                Id = "act:" + list.Count,
                Title = title,
                Kind = hint,
                Glyph = glyph,
                TrackUsage = false,
                KeepOpen = keepOpen,
                RequiresConfirm = confirm,
                Execute = run,
            });

        var id = item.Id;
        string main = id switch
        {
            _ when id.StartsWith("app:") => "Uruchom",
            _ when id.StartsWith("win:") => "Przełącz do okna",
            _ when id.StartsWith("clip:") || id.StartsWith("emoji:") => "Wklej",
            _ when id.StartsWith("note:") || item.CopyText != null => "Kopiuj",
            _ when id.StartsWith("rem:") => "Anuluj przypomnienie",
            _ => "Otwórz",
        };
        Add(main, "", "Enter", () =>
        {
            item.Execute();
            if (item.TrackUsage) Usage.Bump(item.Id);
        }, confirm: item.RequiresConfirm);

        if ((id.StartsWith("app:") || id.StartsWith("file:")) && (item.Path ?? item.IconSource) is { } shortcutTarget)
            Add("Utwórz skrót", "", "", () => ShortcutEditorRequested?.Invoke(item.Title, shortcutTarget));

        if (id.StartsWith("rem:"))
        {
            string reminderId = id[4..];
            Add("Odłóż o 10 minut", "", "", () => Reminders.Reschedule(reminderId, DateTime.Now.AddMinutes(10)), keepOpen: true);
            Add("Zmień termin", "", "", () => ReminderEditorRequested?.Invoke(reminderId), keepOpen: true);
        }

        var path = item.Path;
        if (path != null)
        {
            bool isDir = Directory.Exists(path);
            if (isDir && id.StartsWith("file:"))
            {
                foreach (var editor in FolderEditors.Find(_apps))
                    Add("Otwórz w " + editor.Name, "", "", () => FolderEditors.Open(editor.Executable, path));
            }
            if (id.StartsWith("file:") && !isDir && File.Exists(path))
            {
                if (FilePreviewWindow.CanPreview(path))
                    Add("Podgląd", "", "", () => FilePreviewRequested?.Invoke(path), keepOpen: true);
                if (FerrySend.FindExecutable() is { } ferry)
                    Add("Wyślij przez Ferry", "", "", () => FerrySend.Start(ferry, path));
            }
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (!isDir && ext is ".exe" or ".lnk" or ".bat" or ".cmd" or ".msi")
                Add("Uruchom jako administrator", "", "", () =>
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "runas" }));
            if (File.Exists(path) || isDir)
                Add("Pokaż w folderze", "", "Ctrl+Enter", () => RevealInExplorer(path));
            if (!isDir && File.Exists(path) && id.StartsWith("file:"))
                Add("Otwórz za pomocą…", "", "", () =>
                    Process.Start(new ProcessStartInfo("rundll32.exe", $"shell32.dll,OpenAs_RunDLL {path}") { UseShellExecute = true }));
            var termDir = isDir ? path : Path.GetDirectoryName(path);
            if (termDir != null && Directory.Exists(termDir))
                Add("Otwórz terminal tutaj", "", "", () => OpenTerminal(termDir));
            Add("Kopiuj ścieżkę", "", "", () => Paster.Copy(path));
        }

        if (item.CopyText != null && main != "Kopiuj")
            Add("Kopiuj", "", "", () => Paster.Copy(item.CopyText));

        if (id.StartsWith("clip:") && item.CopyText is { } clipText)
            Add("Usuń z historii schowka", "", "", () => ClipboardHistory.Remove(clipText), keepOpen: true);
        if (id.StartsWith("note:"))
            Add("Usuń notatkę", "", "", () => Notes.Delete(id[5..]), keepOpen: true, confirm: true);
        if (item.Hwnd != IntPtr.Zero)
            Add("Zamknij okno", "", "", () => WindowList.Close(item.Hwnd));

        if (item.CanPin)
        {
            bool pinned = Settings.Current.IsPinned(id);
            Add(pinned ? "Odepnij" : "Przypnij na górze", "", "Ctrl+P",
                () => Settings.Current.TogglePin(id, item.Title), keepOpen: true);
            Add("Ukryj w wynikach", "", "Ctrl+H", () => Settings.Current.Hide(id, item.Title), keepOpen: true);
        }
        if (item.TrackUsage && Usage.Top(200).Contains(id))
            Add("Usuń z ostatnio używanych", "", "Ctrl+Del", () => Usage.Forget(id), keepOpen: true);

        if (id.StartsWith("app:") || id.StartsWith("file:") || id.StartsWith("win:"))
            Add("Kopiuj nazwę", "", "", () => Paster.Copy(item.Title));
        return list;
    }

    private static void OpenTerminal(string dir)
    {
        try
        {
            Process.Start(new ProcessStartInfo("wt.exe", $"-d \"{dir}\"") { UseShellExecute = true });
        }
        catch
        {
            Process.Start(new ProcessStartInfo("cmd.exe") { UseShellExecute = true, WorkingDirectory = dir });
        }
    }
}
