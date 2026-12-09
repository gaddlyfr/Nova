using System.IO;

namespace Nova.Core;

public static class AppPaths
{
    private static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    public static readonly string DataDir = Path.Combine(AppData, "Nova");

    /// <summary>Moves data from the old name (WinLaunch) on first run of Nova.</summary>
    public static void MigrateLegacy()
    {
        try
        {
            var legacy = Path.Combine(AppData, "WinLaunch");
            if (Directory.Exists(legacy) && !Directory.Exists(DataDir))
                Directory.Move(legacy, DataDir);
        }
        catch { /* not critical */ }
    }
}
