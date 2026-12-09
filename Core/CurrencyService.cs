using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace Nova.Core;

/// <summary>Exchange rates from the National Bank of Poland (NBP, table A), cached on disk.</summary>
public sealed class CurrencyService
{
    private const string Url = "https://api.nbp.pl/api/exchangerates/tables/A?format=json";
    private static readonly string CacheFile = Path.Combine(AppPaths.DataDir, "rates.json");

    private Dictionary<string, double> _rates = new(StringComparer.OrdinalIgnoreCase) { ["PLN"] = 1 };

    public string? Date { get; private set; }
    public bool Loaded => _rates.Count > 1;

    private sealed record CacheModel(string Date, Dictionary<string, double> Rates);

    public async Task InitAsync()
    {
        try
        {
            if (File.Exists(CacheFile))
            {
                var c = JsonSerializer.Deserialize<CacheModel>(await File.ReadAllTextAsync(CacheFile));
                if (c != null) Apply(c.Date, c.Rates);
            }
        }
        catch { /* corrupted cache — ignore */ }

        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Nova/0.1");
            var json = await http.GetStringAsync(Url);
            using var doc = JsonDocument.Parse(json);
            var table = doc.RootElement[0];
            var date = table.GetProperty("effectiveDate").GetString() ?? "";
            var rates = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in table.GetProperty("rates").EnumerateArray())
                rates[r.GetProperty("code").GetString()!] = r.GetProperty("mid").GetDouble();
            Apply(date, rates);
            Directory.CreateDirectory(AppPaths.DataDir);
            await File.WriteAllTextAsync(CacheFile, JsonSerializer.Serialize(new CacheModel(date, rates)));
        }
        catch { /* offline — keep cached rates */ }
    }

    private void Apply(string date, Dictionary<string, double> rates)
    {
        var copy = new Dictionary<string, double>(rates, StringComparer.OrdinalIgnoreCase) { ["PLN"] = 1 };
        _rates = copy;
        Date = date;
    }

    public bool IsKnown(string code) => _rates.ContainsKey(code);

    public bool TryConvert(double amount, string from, string to, out double result)
    {
        result = 0;
        var r = _rates;
        if (!r.TryGetValue(from, out var f) || !r.TryGetValue(to, out var t) || t == 0) return false;
        result = amount * f / t;
        return true;
    }
}
