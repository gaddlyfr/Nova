using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Nova.Core;

/// <summary>Copies text and pastes it into the window that was active before Nova opened.</summary>
public static class Paster
{
    /// <summary>Foreground window captured when the launcher was shown.</summary>
    public static IntPtr Target { get; set; }

    /// <summary>Nova's own window — the clipboard owner for text Nova copies.</summary>
    public static IntPtr Owner { get; set; }

    /// <summary>Returns false when the clipboard stayed locked by another program.</summary>
    /// <remarks>
    /// Plain Win32 instead of WPF's Clipboard.SetText: the OLE version pumps messages while flushing,
    /// clipboard listeners (Windows clipboard history, Nova itself) open the clipboard meanwhile and the
    /// flush fails — the copy then took seconds and gave up.
    /// </remarks>
    public static bool Copy(string text)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (!Native.OpenClipboard(Owner))
            {
                Thread.Sleep(25);
                continue;
            }
            try
            {
                Native.EmptyClipboard();
                var bytes = (text.Length + 1) * 2;
                var mem = Native.GlobalAlloc(Native.GMEM_MOVEABLE, (UIntPtr)bytes);
                if (mem == IntPtr.Zero) return false;
                var ptr = Native.GlobalLock(mem);
                if (ptr == IntPtr.Zero)
                {
                    Native.GlobalFree(mem);
                    return false;
                }
                Marshal.Copy(text.ToCharArray(), 0, ptr, text.Length);
                Marshal.WriteInt16(ptr, text.Length * 2, 0);
                Native.GlobalUnlock(mem);
                if (Native.SetClipboardData(Native.CF_UNICODETEXT, mem) == IntPtr.Zero)
                {
                    Native.GlobalFree(mem); // ownership passes to the system only on success
                    return false;
                }
            }
            finally
            {
                Native.CloseClipboard();
            }
            ClipboardHistory.IgnoreCurrent(); // our own copy should not show up in the history
            return true;
        }
        Log.Write("Clipboard locked — copy failed");
        return false;
    }

    /// <summary>Puts the text on the clipboard and sends Ctrl+V to the previous window (or just copies).</summary>
    public static void Paste(string text)
    {
        if (!Copy(text)) return; // never paste stale clipboard content
        var target = Target;
        if (target == IntPtr.Zero || !Native.IsWindow(target)) return;
        Native.SetForegroundWindow(target);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (Native.GetForegroundWindow() == target) Native.SendCtrlV();
        };
        timer.Start();
    }
}

public sealed record ClipEntry(string Text, DateTime Time);

/// <summary>
/// Recent text copied anywhere in Windows. Kept only in memory (never written to disk);
/// respects the formats password managers use to opt out of clipboard history.
/// </summary>
public static class ClipboardHistory
{
    private const int MaxEntries = 50;
    private const int MaxLength = 20_000;
    private static readonly List<ClipEntry> Entries = [];
    private static uint _ignoredSequence;

    public static IReadOnlyList<ClipEntry> Items => Entries;

    /// <summary>Marks the current clipboard content (just set by Nova) as not to be recorded.</summary>
    public static void IgnoreCurrent() => _ignoredSequence = Native.GetClipboardSequenceNumber();

    public static void Clear() => Entries.Clear();

    public static void Remove(string text) => Entries.RemoveAll(e => e.Text == text);

    // Formats password managers and other apps set to keep content out of clipboard history.
    private static readonly uint ExcludeFormat = Native.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint ViewerIgnoreFormat = Native.RegisterClipboardFormat("Clipboard Viewer Ignore");
    private static readonly uint HistoryFormat = Native.RegisterClipboardFormat("CanIncludeInClipboardHistory");

    /// <summary>Called on WM_CLIPBOARDUPDATE.</summary>
    public static void OnClipboardChanged(IntPtr owner)
    {
        if (!Settings.Current.ClipboardHistory || Native.GetClipboardSequenceNumber() == _ignoredSequence) return;
        if (Native.IsClipboardFormatAvailable(ExcludeFormat) || Native.IsClipboardFormatAvailable(ViewerIgnoreFormat)) return;
        if (!Native.IsClipboardFormatAvailable(Native.CF_UNICODETEXT)) return;

        // Plain Win32 instead of WPF's OLE clipboard: the OLE data object kept the clipboard busy,
        // so the next copy (Nova's own paste) waited seconds and failed.
        var text = ReadText(owner);
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength) return;

        Entries.RemoveAll(e => e.Text == text);
        Entries.Insert(0, new ClipEntry(text, DateTime.Now));
        if (Entries.Count > MaxEntries) Entries.RemoveRange(MaxEntries, Entries.Count - MaxEntries);
    }

    private static string? ReadText(IntPtr owner)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (!Native.OpenClipboard(owner))
            {
                Thread.Sleep(20);
                continue;
            }
            try
            {
                if (Native.IsClipboardFormatAvailable(HistoryFormat))
                {
                    var flag = Native.GetClipboardData(HistoryFormat);
                    var p = flag == IntPtr.Zero ? IntPtr.Zero : Native.GlobalLock(flag);
                    if (p != IntPtr.Zero)
                    {
                        int allowed = System.Runtime.InteropServices.Marshal.ReadInt32(p);
                        Native.GlobalUnlock(flag);
                        if (allowed == 0) return null;
                    }
                }

                var h = Native.GetClipboardData(Native.CF_UNICODETEXT);
                if (h == IntPtr.Zero) return null;
                var ptr = Native.GlobalLock(h);
                if (ptr == IntPtr.Zero) return null;
                try
                {
                    int maxChars = (int)Math.Min((ulong)Native.GlobalSize(h) / 2, (ulong)MaxLength + 1);
                    var s = System.Runtime.InteropServices.Marshal.PtrToStringUni(ptr, maxChars);
                    int nul = s.IndexOf('\0');
                    return nul >= 0 ? s[..nul] : s;
                }
                finally
                {
                    Native.GlobalUnlock(h);
                }
            }
            catch (Exception ex)
            {
                Log.Write("Clipboard read failed: " + ex.Message);
                return null;
            }
            finally
            {
                Native.CloseClipboard();
            }
        }
        return null;
    }
}
