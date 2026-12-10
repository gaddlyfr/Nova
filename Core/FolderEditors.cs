using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Nova.Core;

internal static class FolderEditors
{
    public static IEnumerable<(string Name, string Executable)> Find(IEnumerable<AppEntry> apps)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var code = Locate("Code.exe", apps,
            Path.Combine(local, "Programs", "Microsoft VS Code", "Code.exe"),
            Path.Combine(programs, "Microsoft VS Code", "Code.exe"));
        if (code != null) yield return ("VS Code", code);

        var rider = Locate("rider64.exe", apps) ?? FindRider(Path.Combine(local, "Programs")) ??
            FindRider(Path.Combine(programs, "JetBrains"));
        if (rider != null) yield return ("Riderze", rider);
    }

    private static string? Locate(string executable, IEnumerable<AppEntry> apps, params string[] defaults)
    {
        var indexed = apps.Select(app => app.Path).FirstOrDefault(path =>
            path.EndsWith("\\" + executable, StringComparison.OrdinalIgnoreCase) && File.Exists(path));
        if (indexed != null) return indexed;

        var installed = defaults.FirstOrDefault(File.Exists);
        if (installed != null) return installed;

        const string appPaths = @"Software\Microsoft\Windows\CurrentVersion\App Paths\";
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var key = hive.OpenSubKey(appPaths + executable);
            if (key?.GetValue(null) is string registered && File.Exists(registered.Trim('"')))
                return registered.Trim('"');
        }

        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Where(folder => !string.IsNullOrWhiteSpace(folder))
            .Select(folder => Path.Combine(folder.Trim().Trim('"'), executable))
            .FirstOrDefault(File.Exists);
    }

    private static string? FindRider(string directory)
    {
        if (!Directory.Exists(directory)) return null;
        try
        {
            return new DirectoryInfo(directory).EnumerateDirectories("*Rider*")
                .OrderByDescending(dir => dir.LastWriteTimeUtc)
                .Select(dir => Path.Combine(dir.FullName, "bin", "rider64.exe"))
                .FirstOrDefault(File.Exists);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void Open(string executable, string folder)
    {
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("Folder nie jest już dostępny.");
        var start = new ProcessStartInfo(executable);
        start.ArgumentList.Add(folder);
        Process.Start(start);
    }
}