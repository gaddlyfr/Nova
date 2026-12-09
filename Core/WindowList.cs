using System.Diagnostics;
using System.IO;
using System.Text;

namespace Nova.Core;

public sealed record OpenWindow(IntPtr Hwnd, string Title, string ProcessName, string? ExePath, string NormText);

/// <summary>Top-level windows as shown in Alt+Tab (captured each time the launcher opens).</summary>
public static class WindowList
{
    private static readonly string[] SkipClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    public static List<OpenWindow> Snapshot()
    {
        var own = (uint)Environment.ProcessId;
        var list = new List<OpenWindow>();
        var names = new Dictionary<uint, (string Name, string? Path)>();

        Native.EnumWindows((hwnd, _) =>
        {
            try
            {
                if (!Native.IsWindowVisible(hwnd)) return true;
                if (Native.GetWindow(hwnd, Native.GW_OWNER) != IntPtr.Zero) return true;
                long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
                if ((ex & Native.WS_EX_TOOLWINDOW) != 0 && (ex & Native.WS_EX_APPWINDOW) == 0) return true;
                if ((ex & Native.WS_EX_NOACTIVATE) != 0) return true;
                if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return true;

                int len = Native.GetWindowTextLength(hwnd);
                if (len == 0) return true;
                var sb = new StringBuilder(len + 1);
                Native.GetWindowText(hwnd, sb, sb.Capacity);
                var title = sb.ToString().Trim();
                if (title.Length == 0) return true;

                var cls = new StringBuilder(256);
                Native.GetClassName(hwnd, cls, cls.Capacity);
                if (SkipClasses.Contains(cls.ToString())) return true;

                Native.GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == own) return true;
                if (!names.TryGetValue(pid, out var proc))
                {
                    var path = Native.ProcessPath(pid);
                    string name = path != null ? Path.GetFileNameWithoutExtension(path) : "";
                    if (path != null)
                    {
                        try
                        {
                            var desc = FileVersionInfo.GetVersionInfo(path).FileDescription;
                            if (!string.IsNullOrWhiteSpace(desc)) name = desc.Trim();
                        }
                        catch { /* no version info */ }
                    }
                    names[pid] = proc = (name, path);
                }
                list.Add(new OpenWindow(hwnd, title, proc.Name, proc.Path, Text.Norm(title + " " + proc.Name)));
            }
            catch { /* window vanished meanwhile */ }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static void Activate(IntPtr hwnd)
    {
        if (Native.IsIconic(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);
        Native.SetForegroundWindow(hwnd);
    }

    public static void Close(IntPtr hwnd) => Native.PostMessage(hwnd, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
}
