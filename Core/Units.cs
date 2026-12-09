using System.Globalization;
using System.Text.RegularExpressions;

namespace Nova.Core;

/// <summary>Unit converter: "5 km na mile", "100 f na c", "2 gb na mb", "90 km/h w m/s".</summary>
public static partial class Units
{
    private sealed record Unit(string Category, string Symbol, double Factor, string[] Aliases);

    // Factor = value of one unit in the category's base unit (m, kg, l, m², m/s, s, B).
    private static readonly Unit[] All =
    [
        new("długość", "mm", 0.001, ["mm", "milimetr", "milimetry", "milimetrow", "millimeter", "millimeters"]),
        new("długość", "cm", 0.01, ["cm", "centymetr", "centymetry", "centymetrow", "centimeter", "centimeters"]),
        new("długość", "m", 1, ["m", "metr", "metry", "metrow", "meter", "meters", "metre", "metres"]),
        new("długość", "km", 1000, ["km", "kilometr", "kilometry", "kilometrow", "kilometer", "kilometers"]),
        new("długość", "in", 0.0254, ["in", "inch", "inches", "cal", "cale", "cali", "\""]),
        new("długość", "ft", 0.3048, ["ft", "foot", "feet", "stopa", "stopy", "stop"]),
        new("długość", "yd", 0.9144, ["yd", "yard", "yards", "jard", "jardy"]),
        new("długość", "mi", 1609.344, ["mi", "mila", "mile", "mil", "miles"]),
        new("długość", "nmi", 1852, ["nmi", "mila morska", "mile morskie", "nautical mile"]),

        new("masa", "mg", 1e-6, ["mg", "miligram", "miligramy"]),
        new("masa", "g", 0.001, ["g", "gram", "gramy", "gramow", "grams"]),
        new("masa", "dag", 0.01, ["dag", "dkg", "dekagram", "deka"]),
        new("masa", "kg", 1, ["kg", "kilogram", "kilogramy", "kilogramow", "kilo", "kilograms"]),
        new("masa", "t", 1000, ["t", "tona", "tony", "ton", "tonne", "tonnes"]),
        new("masa", "oz", 0.028349523125, ["oz", "uncja", "uncje", "uncji", "ounce", "ounces"]),
        new("masa", "lb", 0.45359237, ["lb", "lbs", "funt", "funty", "funtow", "pound", "pounds"]),
        new("masa", "st", 6.35029318, ["st", "stone"]),

        new("objętość", "ml", 0.001, ["ml", "mililitr", "mililitry", "milliliter"]),
        new("objętość", "l", 1, ["l", "litr", "litry", "litrow", "liter", "liters", "litre"]),
        new("objętość", "m³", 1000, ["m3", "m³", "metr szescienny", "metry szescienne"]),
        new("objętość", "gal", 3.785411784, ["gal", "galon", "galony", "gallon", "gallons"]),
        new("objętość", "fl oz", 0.0295735295625, ["fl oz", "floz"]),
        new("objętość", "cup", 0.2365882365, ["cup", "cups", "szklanka", "szklanki"]),

        new("powierzchnia", "m²", 1, ["m2", "m²", "metr kwadratowy", "metry kwadratowe"]),
        new("powierzchnia", "km²", 1e6, ["km2", "km²"]),
        new("powierzchnia", "ha", 1e4, ["ha", "hektar", "hektary", "hektarow"]),
        new("powierzchnia", "a", 100, ["ar", "ary"]),
        new("powierzchnia", "ft²", 0.09290304, ["ft2", "ft²", "sq ft"]),
        new("powierzchnia", "ac", 4046.8564224, ["ac", "akr", "akry", "acre", "acres"]),

        new("prędkość", "km/h", 1 / 3.6, ["km/h", "kmh", "kph"]),
        new("prędkość", "m/s", 1, ["m/s"]),
        new("prędkość", "mph", 0.44704, ["mph", "mi/h"]),
        new("prędkość", "kn", 0.514444, ["kn", "wezel", "wezly", "knot", "knots"]),

        new("czas", "ms", 0.001, ["ms", "milisekunda", "milisekundy", "millisecond", "milliseconds"]),
        new("czas", "s", 1, ["s", "sek", "sekunda", "sekundy", "sekund", "second", "seconds", "sec"]),
        new("czas", "min", 60, ["min", "minuta", "minuty", "minut", "minute", "minutes"]),
        new("czas", "h", 3600, ["h", "godz", "godzina", "godziny", "godzin", "hour", "hours"]),
        new("czas", "dni", 86400, ["d", "dzien", "dni", "doba", "day", "days"]),
        new("czas", "tyg.", 604800, ["tydzien", "tygodnie", "tygodni", "week", "weeks", "tyg"]),
        new("czas", "lat", 31557600, ["rok", "lata", "lat", "year", "years"]),

        new("dane", "B", 1, ["b", "bajt", "bajty", "bajtow", "byte", "bytes"]),
        new("dane", "KB", 1024, ["kb", "kib", "kilobajt", "kilobajty"]),
        new("dane", "MB", 1024d * 1024, ["mb", "mib", "megabajt", "megabajty"]),
        new("dane", "GB", 1024d * 1024 * 1024, ["gb", "gib", "gigabajt", "gigabajty", "giga"]),
        new("dane", "TB", 1024d * 1024 * 1024 * 1024, ["tb", "tib", "terabajt", "terabajty"]),
    ];

    private static readonly Dictionary<string, Unit> ByAlias = All
        .SelectMany(u => u.Aliases.Select(a => (Alias: Text.Norm(a), Unit: u)))
        .GroupBy(x => x.Alias)
        .ToDictionary(g => g.Key, g => g.First().Unit);

    private static readonly Dictionary<string, string> Temperatures = new()
    {
        ["c"] = "C", ["°c"] = "C", ["celsius"] = "C", ["celsjusz"] = "C", ["celsjusza"] = "C", ["stopni c"] = "C",
        ["f"] = "F", ["°f"] = "F", ["fahrenheit"] = "F", ["fahrenheita"] = "F", ["stopni f"] = "F",
        ["k"] = "K", ["kelvin"] = "K", ["kelwin"] = "K", ["kelwiny"] = "K", ["kelwinow"] = "K",
    };

    [GeneratedRegex(@"^(-?[\d\s]*[.,]?\d+)\s*(.+?)\s+(?:na|to|w|in|do|->|=|>)\s+(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex QueryRegex();

    public sealed record Conversion(string Title, string Copy, string Category);

    public static bool TryConvert(string query, out Conversion? result)
    {
        result = null;
        var m = QueryRegex().Match(query.Trim());
        if (!m.Success) return false;

        var raw = m.Groups[1].Value.Replace(" ", "").Replace(',', '.');
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount)) return false;
        var fromKey = Text.Norm(m.Groups[2].Value.Trim());
        var toKey = Text.Norm(m.Groups[3].Value.Trim());

        if (Temperatures.TryGetValue(fromKey, out var tf) && Temperatures.TryGetValue(toKey, out var tt))
        {
            double c = tf switch { "F" => (amount - 32) * 5 / 9, "K" => amount - 273.15, _ => amount };
            double v = tt switch { "F" => c * 9 / 5 + 32, "K" => c + 273.15, _ => c };
            string Sym(string t) => t == "K" ? "K" : "°" + t;
            result = Make(amount, Sym(tf), v, Sym(tt), "temperatura");
            return true;
        }

        if (!ByAlias.TryGetValue(fromKey, out var from) || !ByAlias.TryGetValue(toKey, out var to)) return false;
        if (from.Category != to.Category || from == to) return false;
        result = Make(amount, from.Symbol, amount * from.Factor / to.Factor, to.Symbol, from.Category);
        return true;
    }

    private static Conversion Make(double amount, string fromSym, double value, string toSym, string category)
    {
        var culture = CultureInfo.CurrentCulture;
        string Fmt(double v) => Math.Abs(v) >= 1e12 || (v != 0 && Math.Abs(v) < 1e-6)
            ? v.ToString("G6", culture)
            : Math.Round(v, Math.Abs(v) >= 100 ? 2 : 6).ToString("#,0.######", culture);
        var copy = Math.Abs(value) >= 1e12 || (value != 0 && Math.Abs(value) < 1e-6)
            ? value.ToString("G6", culture)
            : Math.Round(value, 6).ToString("0.######", culture);
        return new Conversion($"{Fmt(amount)} {fromSym} = {Fmt(value)} {toSym}", copy, category);
    }
}
