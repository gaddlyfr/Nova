using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nova.Core;

/// <summary>Loads shell icons on a dedicated STA thread and caches them.</summary>
public static class IconLoader
{
    private record Job(string Key, bool IconOnly, Dispatcher Dispatcher, Action<ImageSource> Done);

    private static readonly BlockingCollection<Job> Queue = new();
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    static IconLoader()
    {
        var t = new Thread(Loop) { IsBackground = true, Name = "IconLoader" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    public static bool TryGetCached(string key, out ImageSource? image) => Cache.TryGetValue(key, out image);

    public static void Request(string key, bool iconOnly, Action<ImageSource> done)
    {
        if (Cache.TryGetValue(key, out var cached))
        {
            if (cached != null) done(cached);
            return;
        }
        Queue.Add(new Job(key, iconOnly, Dispatcher.CurrentDispatcher, done));
    }

    private static void Loop()
    {
        foreach (var job in Queue.GetConsumingEnumerable())
        {
            ImageSource? img;
            if (!Cache.TryGetValue(job.Key, out img))
            {
                try { img = Native.LoadShellImage(job.Key, 64, job.IconOnly); }
                catch { img = null; }
                Cache[job.Key] = img;
            }
            if (img != null)
                job.Dispatcher.BeginInvoke(() => job.Done(img));
        }
    }
}
