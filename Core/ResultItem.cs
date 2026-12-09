using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace Nova.Core;

public sealed class ResultItem : INotifyPropertyChanged
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required Action Execute { get; init; }

    /// <summary>Kind label shown on the right (Aplikacja, Plik, …).</summary>
    public string Kind { get; init; } = "";

    /// <summary>Segoe Fluent Icons glyph used when there is no real icon.</summary>
    public string Glyph { get; init; } = "";

    /// <summary>Parsing name for the shell icon (file path or shell:AppsFolder\ID).</summary>
    public string? IconSource { get; init; }
    public bool IconOnly { get; init; } = true;

    /// <summary>File / folder / program path — enables path actions (Tab).</summary>
    public string? Path { get; init; }

    /// <summary>Text for the "Kopiuj" action (calculator, currency, clipboard, notes…).</summary>
    public string? CopyText { get; init; }

    /// <summary>Color emoji shown instead of the icon.</summary>
    public string Emoji { get; init; } = "";
    public Visibility EmojiVisibility => Emoji.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Window handle for open-window results.</summary>
    public IntPtr Hwnd { get; init; }

    /// <summary>Action rows: run without closing the launcher, then go back to the results.</summary>
    public bool KeepOpen { get; init; }

    /// <summary>Ctrl+Enter action (e.g. show in folder).</summary>
    public Action? OpenLocation { get; init; }

    /// <summary>Destructive actions need a second Enter.</summary>
    public bool RequiresConfirm { get; init; }
    public bool TrackUsage { get; init; } = true;
    public bool IsFallback { get; init; }

    /// <summary>Shown with a pin mark; set by the search engine.</summary>
    public bool Pinned { get; set; }
    public Visibility PinVisibility => Pinned ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Only apps, commands and files can be pinned or hidden (not calculator results etc.).</summary>
    public bool CanPin => TrackUsage && (Id.StartsWith("app:") || Id.StartsWith("sys:") || Id.StartsWith("file:") || Id.StartsWith("cut:"));

    private string _subtitle = "";
    private string _originalSubtitle = "";
    public string Subtitle
    {
        get => _subtitle;
        init { _subtitle = value; _originalSubtitle = value; }
    }

    public Visibility SubtitleVisibility => string.IsNullOrEmpty(_subtitle) ? Visibility.Collapsed : Visibility.Visible;

    private ImageSource? _icon;
    public ImageSource? Icon
    {
        get => _icon;
        private set
        {
            _icon = value;
            OnChanged();
            OnChanged(nameof(GlyphVisibility));
        }
    }

    public Visibility GlyphVisibility => _icon == null && Emoji.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    public bool Armed { get; private set; }

    public void Arm()
    {
        Armed = true;
        SetSubtitle("Naciśnij Enter jeszcze raz, aby potwierdzić");
    }

    public void Disarm()
    {
        if (!Armed) return;
        Armed = false;
        SetSubtitle(_originalSubtitle);
    }

    private void SetSubtitle(string s)
    {
        _subtitle = s;
        OnChanged(nameof(Subtitle));
        OnChanged(nameof(SubtitleVisibility));
    }

    public void EnsureIcon()
    {
        if (_icon != null || IconSource == null) return;
        if (IconLoader.TryGetCached(IconSource, out var cached))
        {
            if (cached != null) Icon = cached;
            return;
        }
        IconLoader.Request(IconSource, IconOnly, img => Icon = img);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
