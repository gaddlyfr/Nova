using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace Nova.Core;

/// <summary>Checks GitHub Releases (gaddlyfr/Nova) for a newer version. Nothing is sent besides the request itself.</summary>
public static class Updates
{
    private const string Api = "https://api.github.com/repos/gaddlyfr/Nova/releases/latest";
    public const string ReleasesPage = "https://github.com/gaddlyfr/Nova/releases/latest";

    public static Version Current { get; } =
        Assembly.GetExecutingAssembly().GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(v.Build, 0)) : new Version(0, 0, 0);

    public static string CurrentLabel => Current.ToString(3);

    /// <summary>Newer version found by the last check (null = up to date / not checked).</summary>
    public static string? Available { get; private set; }
    public static string AvailableUrl { get; private set; } = ReleasesPage;

    public static event Action? Changed;

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"Nova/{CurrentLabel}");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    /// <summary>Returns true when the check succeeded (regardless of whether an update exists).</summary>
    public static async Task<bool> CheckAsync()
    {
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(Api));
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            var url = doc.RootElement.TryGetProperty("html_url", out var u) ? u.GetString() : null;
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest)) return false;
            latest = new Version(latest.Major, latest.Minor, Math.Max(latest.Build, 0));

            var before = Available;
            Available = latest > Current ? latest.ToString(3) : null;
            AvailableUrl = url ?? ReleasesPage;
            if (before != Available) Changed?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("Update check failed: " + ex.Message);
            return false;
        }
    }
}
