using System.IO;
using System.Text.Json;

namespace Nova.Core;

/// <summary>Remembers how often each result was launched, to rank favourites higher.</summary>
public sealed class UsageStore
{
    private static readonly string FilePath = Path.Combine(AppPaths.DataDir, "usage.json");

    private sealed class Entry
    {
        public int Count { get; set; }
        public DateTime Last { get; set; }
    }

    private readonly Dictionary<string, Entry> _entries;

    private UsageStore(Dictionary<string, Entry> entries) => _entries = entries;

    public static UsageStore Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var d = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(FilePath));
                if (d != null) return new UsageStore(d);
            }
        }
        catch { /* ignore */ }
        return new UsageStore(new Dictionary<string, Entry>());
    }

    public int Boost(string id) =>
        _entries.TryGetValue(id, out var e) ? Math.Min(e.Count, 20) * 15 : 0;

    public void Bump(string id)
    {
        if (!_entries.TryGetValue(id, out var e)) _entries[id] = e = new Entry();
        e.Count++;
        e.Last = DateTime.Now;
        Save();
    }

    public void Clear()
    {
        _entries.Clear();
        Save();
    }

    public void Forget(string id)
    {
        if (_entries.Remove(id)) Save();
    }

    /// <summary>Most relevant ids for the empty query: frequency weighted by recency.</summary>
    public IEnumerable<string> Top(int n) =>
        _entries.OrderByDescending(kv => kv.Value.Count / (1 + (DateTime.Now - kv.Value.Last).TotalDays / 7))
            .Take(n).Select(kv => kv.Key);

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(_entries));
        }
        catch { /* ignore */ }
    }
}
