using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nova.Core;

public sealed class Reminder
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime Due { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>"przypomnij 15m wyjmij pranie", "przypomnij 18:30 trening", "timer 5m". Stored in reminders.json.</summary>
public static partial class Reminders
{
    private static readonly string FilePath = Path.Combine(AppPaths.DataDir, "reminders.json");
    private static List<Reminder> _items = [];

    public static IReadOnlyList<Reminder> Pending => _items.OrderBy(r => r.Due).ToList();

    /// <summary>Raised on the UI thread when a reminder is due (late = it fired while Nova was off).</summary>
    public static event Action<Reminder, bool>? Fired;

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                _items = JsonSerializer.Deserialize<List<Reminder>>(File.ReadAllText(FilePath)) ?? [];
        }
        catch (Exception ex) { Log.Write("Reminders load failed: " + ex.Message); }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(_items));
        }
        catch (Exception ex) { Log.Write("Reminders save failed: " + ex.Message); }
    }

    public static void Add(DateTime due, string text)
    {
        _items.Add(new Reminder { Due = due, Text = text });
        Save();
    }

    public static void Reschedule(string id, DateTime due)
    {
        var reminder = _items.Find(r => r.Id == id);
        if (reminder == null) throw new InvalidOperationException("Przypomnienie nie jest już dostępne.");
        var oldDue = reminder.Due;
        reminder.Due = due;
        var pendingFile = FilePath + ".tmp";
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(pendingFile, JsonSerializer.Serialize(_items));
            File.Move(pendingFile, FilePath, overwrite: true);
        }
        catch
        {
            reminder.Due = oldDue;
            throw;
        }
    }

    public static void Cancel(string id)
    {
        _items.RemoveAll(r => r.Id == id);
        Save();
    }

    /// <summary>Called periodically; fires everything that is due.</summary>
    public static void Tick(bool startup = false)
    {
        var now = DateTime.Now;
        var due = _items.Where(r => r.Due <= now).ToList();
        if (due.Count == 0) return;
        _items.RemoveAll(r => r.Due <= now);
        Save();
        foreach (var r in due) Fired?.Invoke(r, startup || now - r.Due > TimeSpan.FromMinutes(2));
    }

    // ------------------------------------------------------------ parsing

    [GeneratedRegex(@"^(?:za\s+)?((?:\d+(?:[.,]\d+)?\s*(?:h|godz|godzin[ay]?|godzine|m|min|minut[ay]?|minute|s|sek|sekund[ay]?)\s*)+)(?:\s+(.*))?$", RegexOptions.IgnoreCase)]
    private static partial Regex DurationRegex();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(h|godz\w*|m\w*|s\w*)", RegexOptions.IgnoreCase)]
    private static partial Regex DurationPart();

    [GeneratedRegex(@"^(?:o\s+|at\s+)?(\d{1,2})[:.](\d{2})(?:\s+(.*))?$", RegexOptions.IgnoreCase)]
    private static partial Regex ClockRegex();

    /// <summary>Parses "15m tekst", "1h30m tekst", "za 10 min tekst", "18:30 tekst".</summary>
    public static bool TryParse(string input, out DateTime due, out string text)
    {
        due = default;
        text = "";
        input = input.Trim();

        var d = DurationRegex().Match(input);
        if (d.Success)
        {
            double seconds = 0;
            foreach (Match p in DurationPart().Matches(d.Groups[1].Value))
            {
                var n = double.Parse(p.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
                var u = p.Groups[2].Value.ToLowerInvariant();
                seconds += n * (u.StartsWith('h') || u.StartsWith("godz") ? 3600 : u.StartsWith('s') ? 1 : 60);
            }
            if (seconds < 1 || seconds > 366 * 86400) return false;
            due = DateTime.Now.AddSeconds(seconds);
            text = d.Groups[2].Value.Trim();
            return true;
        }

        var c = ClockRegex().Match(input);
        if (c.Success)
        {
            int h = int.Parse(c.Groups[1].Value), min = int.Parse(c.Groups[2].Value);
            if (h > 23 || min > 59) return false;
            due = DateTime.Today.AddHours(h).AddMinutes(min);
            if (due <= DateTime.Now) due = due.AddDays(1);
            text = c.Groups[3].Value.Trim();
            return true;
        }
        return false;
    }

    public static string Describe(DateTime due)
    {
        var left = due - DateTime.Now;
        string rel;
        if (left.TotalSeconds < 60) rel = $"{Math.Max(1, (int)Math.Round(left.TotalSeconds))} s";
        else if (left.TotalMinutes < 10 && left.Seconds >= 5) rel = $"{(int)left.TotalMinutes} min {left.Seconds} s";
        else if (left.TotalMinutes < 60) rel = $"{(int)Math.Round(left.TotalMinutes)} min";
        else if (left.TotalHours < 24) rel = left.Minutes == 0 ? $"{(int)left.TotalHours} h" : $"{(int)left.TotalHours} h {left.Minutes} min";
        else rel = $"{(int)left.TotalDays} d {left.Hours} h";
        var day = due.Date == DateTime.Today ? "" : due.Date == DateTime.Today.AddDays(1) ? "jutro " : due.ToString("d MMM ", CultureInfo.CurrentCulture);
        return $"za {rel} (o {day}{due:HH:mm})";
    }
}

public sealed class Note
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime Created { get; set; } = DateTime.Now;
    public string Text { get; set; } = "";
}

/// <summary>Quick notes: "notatka kupić mleko"; "notatki" lists them. Stored in notes.json.</summary>
public static class Notes
{
    private static readonly string FilePath = Path.Combine(AppPaths.DataDir, "notes.json");
    private static List<Note> _items = [];

    public static IReadOnlyList<Note> All => _items.OrderByDescending(n => n.Created).ToList();

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                _items = JsonSerializer.Deserialize<List<Note>>(File.ReadAllText(FilePath)) ?? [];
        }
        catch (Exception ex) { Log.Write("Notes load failed: " + ex.Message); }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(_items, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Write("Notes save failed: " + ex.Message); }
    }

    public static void Add(string text)
    {
        _items.Add(new Note { Text = text });
        Save();
    }

    public static void Delete(string id)
    {
        _items.RemoveAll(n => n.Id == id);
        Save();
    }
}
