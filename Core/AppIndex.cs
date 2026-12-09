using System.IO;

namespace Nova.Core;

public sealed record AppEntry(string Name, string Path, string NormName);

/// <summary>
/// Enumerates everything in shell:AppsFolder — the same list as the Start menu "All apps",
/// covering both classic desktop programs and Store/UWP apps.
/// </summary>
public static class AppIndex
{
    private static readonly string[] SkipExtensions = [".chm", ".txt", ".pdf", ".htm", ".html", ".rtf", ".ini", ".log", ".md"];
    private static readonly string[] SkipNames = ["uninstall", "odinstaluj", "readme", "release notes", "license"];

    public static Task<List<AppEntry>> LoadAsync()
    {
        var tcs = new TaskCompletionSource<List<AppEntry>>();
        var t = new Thread(() =>
        {
            try { tcs.SetResult(Load()); }
            catch (Exception ex) { tcs.SetException(ex); }
        }) { IsBackground = true, Name = "AppIndex" };
        t.SetApartmentState(ApartmentState.STA); // Shell.Application is apartment-threaded
        t.Start();
        return tcs.Task;
    }

    private static List<AppEntry> Load()
    {
        var type = Type.GetTypeFromProgID("Shell.Application") ?? throw new InvalidOperationException("Shell.Application unavailable");
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic folder = shell.NameSpace("shell:AppsFolder");
        dynamic items = folder.Items();
        int count = items.Count;

        var list = new List<AppEntry>(count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < count; i++)
        {
            dynamic item = items.Item(i);
            string? name = item.Name;
            string? path = item.Path;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path)) continue;

            var lower = name.ToLowerInvariant();
            if (SkipNames.Any(lower.Contains)) continue;
            var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (SkipExtensions.Contains(ext)) continue;
            if (!seen.Add(name)) continue;

            list.Add(new AppEntry(name, path, Text.Norm(name)));
        }
        return list;
    }
}
