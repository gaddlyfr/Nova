using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Nova.Core;

public sealed record Theme(string Id, string Name, bool Light, Color Background, Color Accent, Color AccentSoft)
{
    /// <summary>Text color that is readable on the accent color.</summary>
    public Color OnAccent => Luminance(Accent) > 0.55 ? Color.FromRgb(20, 20, 24) : Colors.White;

    private static double Luminance(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
}

/// <summary>Color themes. Every color in the UI is a DynamicResource named "Nova.*".</summary>
public static class Themes
{
    private static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);

    public static IReadOnlyList<Theme> All { get; } =
    [
        new("fiolet", "Fiolet", false, Hex("#17141F"), Hex("#8B5CF6"), Hex("#C4B5FD")),
        new("ocean", "Ocean", false, Hex("#11151F"), Hex("#3B82F6"), Hex("#93C5FD")),
        new("turkus", "Turkus", false, Hex("#0F191C"), Hex("#06B6D4"), Hex("#67E8F9")),
        new("mieta", "Mięta", false, Hex("#101A16"), Hex("#10B981"), Hex("#6EE7B7")),
        new("bursztyn", "Bursztyn", false, Hex("#1B1710"), Hex("#F59E0B"), Hex("#FCD34D")),
        new("rubin", "Rubin", false, Hex("#1C1214"), Hex("#EF4444"), Hex("#FCA5A5")),
        new("roz", "Róż", false, Hex("#1C121A"), Hex("#EC4899"), Hex("#F9A8D4")),
        new("grafit", "Grafit", false, Hex("#151515"), Hex("#A3A3A3"), Hex("#E5E5E5")),
        new("jasny", "Jasny", true, Hex("#F7F7FA"), Hex("#7C3AED"), Hex("#6D28D9")),
        WindowsAccent(),
    ];

    public static Theme Get(string id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];

    public static Theme Current { get; private set; } = All[0];

    public static event Action? Applied;

    /// <summary>Theme that follows the accent color picked in Windows settings.</summary>
    private static Theme WindowsAccent()
    {
        var accent = Hex("#8B5CF6");
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (key?.GetValue("AccentColor") is int abgr)
                accent = Color.FromRgb((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));
        }
        catch { /* default */ }
        return new Theme("windows", "Akcent Windows", false,
            Mix(Hex("#141418"), accent, 0.07), accent, Mix(accent, Colors.White, 0.45));
    }

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static Color A(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    public static bool IsAccent(string hex) =>
        hex.Length == 7 && hex[0] == '#' && hex.Skip(1).All(Uri.IsHexDigit);

    public static void Apply(Theme t)
    {
        if (Settings.Current.CustomAccent is { } hex && IsAccent(hex))
        {
            var accent = Hex(hex);
            t = t with { Accent = accent, AccentSoft = Mix(accent, Colors.White, 0.45) };
        }
        Current = t;
        var ink = t.Light ? Color.FromRgb(16, 16, 24) : Colors.White; // base for text and overlays
        var res = Application.Current.Resources;

        void Set(string key, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            res["Nova." + key] = b;
        }

        Set("Bg", A(t.Background, 0xF5));
        Set("BgSolid", t.Background);
        Set("Border", t.Light ? A(t.Accent, 0x40) : A(t.AccentSoft, 0x33));
        Set("Accent", t.Accent);
        Set("AccentText", t.Light ? t.Accent : t.AccentSoft);
        Set("OnAccent", t.OnAccent);
        Set("Selection", A(t.Accent, t.Light ? (byte)0x2E : (byte)0x3D));
        Set("Hover", A(ink, t.Light ? (byte)0x0D : (byte)0x12));
        Set("Text", A(ink, t.Light ? (byte)0xF0 : (byte)0xF2));
        Set("TextDim", A(ink, t.Light ? (byte)0x99 : (byte)0x80));
        Set("TextFaint", A(ink, t.Light ? (byte)0x73 : (byte)0x59));
        Set("Hint", A(ink, t.Light ? (byte)0x66 : (byte)0x4D));
        Set("Icon", A(ink, t.Light ? (byte)0x99 : (byte)0x8C));
        Set("Divider", A(ink, t.Light ? (byte)0x14 : (byte)0x1A));
        Set("Footer", A(ink, t.Light ? (byte)0x08 : (byte)0x0A));
        Set("GlyphBg", A(ink, t.Light ? (byte)0x12 : (byte)0x1C));
        Set("Glyph", A(ink, t.Light ? (byte)0xCC : (byte)0xE6));
        Set("Card", A(ink, t.Light ? (byte)0x0A : (byte)0x0D));

        Applied?.Invoke();
    }
}
