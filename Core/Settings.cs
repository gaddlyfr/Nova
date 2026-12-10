using System.IO;
using System.Text.Json;

namespace Nova.Core;

public sealed class SavedItem
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
}

/// <summary>User preferences, stored in %APPDATA%\Nova\settings.json.</summary>
public sealed class Settings
{
    private static readonly string FilePath = Path.Combine(AppPaths.DataDir, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Current { get; private set; } = new();

    /// <summary>Raised after any change was saved (pins, exclusions, sources…).</summary>
    public static event Action? Changed;

    public string? CustomAccent { get; set; }
    public string LaunchMonitor { get; set; } = "cursor";
    public string Theme { get; set; } = "fiolet";

    /// <summary>alt = Alt+Spacja, ctrlalt = Ctrl+Alt+Spacja, ctrl = Ctrl+Spacja.</summary>
    public string Hotkey { get; set; } = "alt";

    public List<SavedItem> Pinned { get; set; } = [];
    public List<SavedItem> Hidden { get; set; } = [];

    /// <summary>User-defined words (Ustawienia → Skróty).</summary>
    public List<Shortcut> Shortcuts { get; set; } = [];

    /// <summary>File search skips everything inside these folders.</summary>
    public List<string> ExcludedFolders { get; set; } = [];

    /// <summary>Results whose name contains one of these words are not shown.</summary>
    public List<string> ExcludedWords { get; set; } = [];

    public bool ShowFiles { get; set; } = true;
    public bool ShowCalculator { get; set; } = true;
    public bool ShowCurrency { get; set; } = true;
    public bool ShowRecent { get; set; } = true;
    public bool ShowWebFallback { get; set; } = true;
    public bool ShowUnits { get; set; } = true;

    /// <summary>Program path (or "Aplikacja ze Sklepu") under the app name in results.</summary>
    public bool ShowAppPaths { get; set; } = true;
    public bool ShowWindows { get; set; } = true;

    /// <summary>Remember copied text (in memory only) for "schowek".</summary>
    public bool ClipboardHistory { get; set; } = true;

    /// <summary>Ask GitHub Releases for a newer version (at start and twice a day).</summary>
    public bool CheckUpdates { get; set; } = true;

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                Current = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch (Exception ex)
        {
            Log.Write("Settings load failed: " + ex.Message);
            try { File.Copy(FilePath, FilePath + ".bad", overwrite: true); } catch { /* ignore */ }
        }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, Json));
        }
        catch (Exception ex)
        {
            Log.Write("Settings save failed: " + ex.Message);
        }
        Changed?.Invoke();
    }

    // ------------------------------------------------------------- helpers

    public bool IsPinned(string id) => Pinned.Any(p => p.Id == id);
    public bool IsHidden(string id) => Hidden.Any(p => p.Id == id);

    /// <summary>Pins or unpins; returns true when the item is pinned afterwards.</summary>
    public bool TogglePin(string id, string title)
    {
        bool pinned;
        if (Pinned.RemoveAll(p => p.Id == id) > 0) pinned = false;
        else
        {
            Hidden.RemoveAll(p => p.Id == id);
            Pinned.Add(new SavedItem { Id = id, Title = title });
            pinned = true;
        }
        Save();
        return pinned;
    }

    public void Hide(string id, string title)
    {
        Pinned.RemoveAll(p => p.Id == id);
        if (!IsHidden(id)) Hidden.Add(new SavedItem { Id = id, Title = title });
        Save();
    }

    /// <summary>True when a result with this title / path should not be shown.</summary>
    public bool IsExcludedByWords(string normalizedTitle) =>
        ExcludedWords.Count > 0 && ExcludedWords.Any(w => w.Length > 0 && normalizedTitle.Contains(Text.Norm(w)));

    public bool IsInExcludedFolder(string path) =>
        ExcludedFolders.Any(f =>
        {
            var dir = f.TrimEnd('\\', '/');
            return dir.Length > 0 && (path.Equals(dir, StringComparison.OrdinalIgnoreCase)
                                      || path.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase));
        });
}
