using System.IO;
using System.Runtime.InteropServices;

namespace Nova.Core;

internal static class RecentWindowsFiles
{
    private static DateTime _refreshed;
    private static List<string> _paths = [];

    public static IReadOnlyList<string> Get()
    {
        if (DateTime.UtcNow - _refreshed < TimeSpan.FromSeconds(10)) return _paths;

        _refreshed = DateTime.UtcNow;
        _paths = Read();
        return _paths;
    }

    private static List<string> Read()
    {
        var paths = new List<string>();
        var recent = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        if (!Directory.Exists(recent)) return paths;

        object? shell = null;
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return paths;
            shell = Activator.CreateInstance(type);
            if (shell == null) return paths;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in new DirectoryInfo(recent).EnumerateFiles("*.lnk")
                .OrderByDescending(entry => entry.LastWriteTimeUtc).Take(100))
            {
                object? shortcut = null;
                try
                {
                    shortcut = ((dynamic)shell).CreateShortcut(file.FullName);
                    string target = ((dynamic)shortcut).TargetPath;
                    if (Path.IsPathFullyQualified(target) && !target.StartsWith(@"\\", StringComparison.Ordinal) &&
                        !target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && seen.Add(target))
                        paths.Add(target);
                }
                catch (COMException) { }
                finally
                {
                    if (shortcut != null) Marshal.FinalReleaseComObject(shortcut);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException)
        {
            Log.Write("Recent files unavailable: " + ex.Message);
        }
        finally
        {
            if (shell != null) Marshal.FinalReleaseComObject(shell);
        }

        return paths;
    }
}