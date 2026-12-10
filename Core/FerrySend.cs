using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Nova.Core;

internal static class FerrySend
{
    public static string? FindExecutable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (key?.GetValue("Ferry") is string command)
        {
            command = command.Trim();
            int end = command.StartsWith('"') ? command.IndexOf('"', 1) : command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) + 4;
            if (end > 3)
            {
                var executable = command.StartsWith('"') ? command[1..end] : command[..end];
                if (File.Exists(executable)) return executable;
            }
        }

        foreach (var process in Process.GetProcessesByName("Ferry"))
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName is { } path && File.Exists(path)) return path;
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            }
        }

        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Where(folder => !string.IsNullOrWhiteSpace(folder))
            .Select(folder => Path.Combine(folder.Trim().Trim('"'), "Ferry.exe"))
            .FirstOrDefault(File.Exists);
    }

    public static void Start(string executable, string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Plik nie jest już dostępny.", path);
        var start = new ProcessStartInfo(executable);
        start.ArgumentList.Add("--send");
        start.ArgumentList.Add(path);
        Process.Start(start);
    }
}