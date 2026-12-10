using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Nova.Core;

namespace Nova;

public partial class SettingsWindow : Window
{
    private readonly SearchEngine _engine;
    private readonly App _app;

    private readonly ObservableCollection<ResultItem> _pinned = [];
    private readonly ObservableCollection<ResultItem> _hidden = [];
    private readonly ObservableCollection<ResultItem> _pinCandidates = [];
    private readonly ObservableCollection<ResultItem> _hideCandidates = [];
    private readonly ObservableCollection<string> _words = [];
    private readonly ObservableCollection<string> _folders = [];

    public SettingsWindow(SearchEngine engine, App app)
    {
        InitializeComponent();
        _engine = engine;
        _app = app;

        PinnedList.ItemsSource = _pinned;
        HiddenList.ItemsSource = _hidden;
        PinCandidates.ItemsSource = _pinCandidates;
        HideCandidates.ItemsSource = _hideCandidates;
        WordsList.ItemsSource = _words;
        ShortcutsList.ItemsSource = _shortcuts;
        FoldersList.ItemsSource = _folders;

        var version = typeof(App).Assembly.GetName().Version;
        AccentHex.Text = Settings.Current.CustomAccent ?? "";
        VersionText.Text = $"Nova {version?.Major}.{version?.Minor}.{version?.Build}";

        ThemeList.ItemsSource = Themes.All.Select(t => new ThemeCard(t, t.Id == Themes.Current.Id)).ToList();
        BuildHotkeys();
        LoadToggles();
        LoadLists();

        Settings.Changed += LoadLists;
        Closed += (_, _) => Settings.Changed -= LoadLists;
        Loaded += (_, _) => SetWindowIcon();
    }

    // -------------------------------------------------------------- chrome

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (e.OriginalSource is TextBox { Text.Length: > 0 } box) box.Clear();
        else Close();
        e.Handled = true;
    }

    private void OnNav(object sender, RoutedEventArgs e)
    {
        if (PageLook == null) return; // during InitializeComponent
        var nav = (RadioButton)sender;
        PageLook.Visibility = nav == NavLook ? Visibility.Visible : Visibility.Collapsed;
        PagePinned.Visibility = nav == NavPinned ? Visibility.Visible : Visibility.Collapsed;
        PageHidden.Visibility = nav == NavHidden ? Visibility.Visible : Visibility.Collapsed;
        PageShortcuts.Visibility = nav == NavShortcuts ? Visibility.Visible : Visibility.Collapsed;
        PageGeneral.Visibility = nav == NavGeneral ? Visibility.Visible : Visibility.Collapsed;
        PageTitle.Text = (string)nav.Content;
        Scroller.ScrollToTop();
    }

    /// <summary>Taskbar icon in the current theme's accent.</summary>
    private void SetWindowIcon()
    {
        var t = Themes.Current;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var brush = new LinearGradientBrush(Themes.Mix(t.Accent, Colors.Black, 0.3), t.Light ? t.Accent : t.AccentSoft, 45);
            dc.DrawRoundedRectangle(brush, null, new Rect(1, 1, 30, 30), 8, 8);
            var pen = new Pen(Brushes.White, 3.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawEllipse(null, pen, new Point(14, 14), 6, 6);
            dc.DrawLine(pen, new Point(18.5, 18.5), new Point(24, 24));
        }
        var bmp = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        bmp.Freeze();
        Icon = bmp;
    }

    // -------------------------------------------------------------- themes

    public sealed class ThemeCard
    {
        public ThemeCard(Theme t, bool selected)
        {
            Theme = t;
            IsSelected = selected;
            var ink = t.Light ? Color.FromRgb(16, 16, 24) : Colors.White;
            Bg = Solid(t.Background);
            Line = Solid(Color.FromArgb(t.Light ? (byte)0x40 : (byte)0x4D, ink.R, ink.G, ink.B));
            Divider = Solid(Color.FromArgb(0x1A, ink.R, ink.G, ink.B));
            Sel = Solid(Color.FromArgb(t.Light ? (byte)0x2E : (byte)0x4D, t.Accent.R, t.Accent.G, t.Accent.B));
            Accent = Solid(t.Accent);
            Soft = Solid(t.Light ? t.Accent : t.AccentSoft);
        }

        public Theme Theme { get; }
        public string Name => Theme.Name;
        public bool IsSelected { get; }
        public Brush Bg { get; }
        public Brush Line { get; }
        public Brush Divider { get; }
        public Brush Sel { get; }
        public Brush Accent { get; }
        public Brush Soft { get; }

        private static SolidColorBrush Solid(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }
    }

    private void OnApplyAccent(object sender, RoutedEventArgs e)
    {
        var hex = AccentHex.Text.Trim();
        if (!Themes.IsAccent(hex))
        {
            MessageBox.Show(this, "Wpisz kolor w formacie #RRGGBB.", "Własny akcent");
            return;
        }

        SetAccent(hex.ToUpperInvariant());
    }

    private void OnResetAccent(object sender, RoutedEventArgs e) => SetAccent(null);

    private void SetAccent(string? hex)
    {
        Settings.Current.CustomAccent = hex;
        AccentHex.Text = hex ?? "";
        Themes.Apply(Themes.Get(Settings.Current.Theme));
        Settings.Save();
    }

    private void OnThemeChecked(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ThemeCard card || card.Theme.Id == Themes.Current.Id) return;
        Themes.Apply(card.Theme);
        Settings.Current.Theme = card.Theme.Id;
        Settings.Save();
        SetWindowIcon();
    }

    // ------------------------------------------------------- pinned / hidden

    private void LoadLists()
    {
        var s = Settings.Current;
        Fill(_pinned, s.Pinned.Select(_engine.Describe));
        Fill(_hidden, s.Hidden.Select(_engine.Describe));
        Fill(_words, s.ExcludedWords);
        Fill(_folders, s.ExcludedFolders);
        Fill(_shortcuts, s.Shortcuts.OrderBy(x => x.Keyword, StringComparer.CurrentCultureIgnoreCase));
        ShortcutsEmpty.Visibility = _shortcuts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PinnedEmpty.Visibility = _pinned.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        HiddenEmpty.Visibility = _hidden.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateCandidates(PinSearch.Text, _pinCandidates);
        UpdateCandidates(HideSearch.Text, _hideCandidates);
    }

    private static void Fill<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
            if (item is ResultItem r) r.EnsureIcon();
        }
    }

    private void UpdateCandidates(string text, ObservableCollection<ResultItem> target)
    {
        var s = Settings.Current;
        Fill(target, _engine.Candidates(text).Where(r => !s.IsPinned(r.Id) && !s.IsHidden(r.Id)).Take(6));
    }

    private void OnPinSearchChanged(object sender, TextChangedEventArgs e) => UpdateCandidates(PinSearch.Text, _pinCandidates);
    private void OnHideSearchChanged(object sender, TextChangedEventArgs e) => UpdateCandidates(HideSearch.Text, _hideCandidates);

    private void OnCandidateClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ResultItem item) return;
        if (_pinCandidates.Contains(item))
        {
            Settings.Current.TogglePin(item.Id, item.Title);
            PinSearch.Clear();
        }
        else
        {
            Settings.Current.Hide(item.Id, item.Title);
            HideSearch.Clear();
        }
    }

    private static ResultItem? ItemOf(object sender) => ((FrameworkElement)sender).DataContext as ResultItem;

    private void OnUnpin(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } item) return;
        Settings.Current.Pinned.RemoveAll(p => p.Id == item.Id);
        Settings.Save();
    }

    private void OnPinUp(object sender, RoutedEventArgs e) => MovePin(sender, -1);
    private void OnPinDown(object sender, RoutedEventArgs e) => MovePin(sender, +1);

    private void MovePin(object sender, int delta)
    {
        if (ItemOf(sender) is not { } item) return;
        var list = Settings.Current.Pinned;
        int i = list.FindIndex(p => p.Id == item.Id);
        int j = i + delta;
        if (i < 0 || j < 0 || j >= list.Count) return;
        (list[i], list[j]) = (list[j], list[i]);
        Settings.Save();
    }

    private void OnUnhide(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } item) return;
        Settings.Current.Hidden.RemoveAll(p => p.Id == item.Id);
        Settings.Save();
    }

    // ------------------------------------------------------ words / folders

    private void OnWordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        OnAddWord(sender, e);
        e.Handled = true;
    }

    private void OnAddWord(object sender, RoutedEventArgs e)
    {
        var word = WordBox.Text.Trim();
        WordBox.Clear();
        var list = Settings.Current.ExcludedWords;
        if (word.Length == 0 || list.Any(w => w.Equals(word, StringComparison.OrdinalIgnoreCase))) return;
        list.Add(word);
        Settings.Save();
    }

    private void OnAddFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Folder, którego pliki mają się nie pokazywać",
            Multiselect = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        var list = Settings.Current.ExcludedFolders;
        foreach (var f in dialog.FolderNames)
            if (!list.Any(x => x.Equals(f, StringComparison.OrdinalIgnoreCase)))
                list.Add(f);
        Settings.Save();
    }

    private void OnRemoveString(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not string value) return;
        var owner = FindParent<ItemsControl>((DependencyObject)sender);
        var list = owner == FoldersList ? Settings.Current.ExcludedFolders : Settings.Current.ExcludedWords;
        list.Remove(value);
        Settings.Save();
    }

    // ------------------------------------------------------------- shortcuts

    private readonly ObservableCollection<Shortcut> _shortcuts = [];
    private Shortcut? _editing;

    public void NewShortcut(string name, string target)
    {
        ResetShortcutForm();
        NavShortcuts.IsChecked = true;
        OnNav(NavShortcuts, new RoutedEventArgs());
        CutName.Text = name;
        CutTarget.Text = target;
        CutCancel.Visibility = Visibility.Visible;
        CutKeyword.Focus();
    }

    private void OnShortcutKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        OnSaveShortcut(sender, e);
        e.Handled = true;
    }

    private void OnSaveShortcut(object sender, RoutedEventArgs e)
    {
        var keyword = CutKeyword.Text.Trim().ToLowerInvariant();
        var target = CutTarget.Text.Trim();
        var name = CutName.Text.Trim();
        string? error = keyword.Length == 0 ? "Wpisz słowo, np. szkola."
            : keyword.Contains(' ') ? "Słowo nie może mieć spacji."
            : target.Length == 0 ? "Wpisz adres, plik, folder albo > polecenie."
            : Settings.Current.Shortcuts.Any(s => s != _editing && Text.Norm(s.Keyword) == Text.Norm(keyword)) ? $"Skrót „{keyword}” już istnieje."
            : null;
        CutError.Text = error ?? "";
        CutError.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
        if (error != null) return;

        // "www.x.pl" / "x.pl" → https://
        if (!target.StartsWith('>') && !target.Contains("://") && !target.Contains(':') && !target.StartsWith("\\\\")
            && target.Contains('.') && !target.Contains(' ') && !File.Exists(target))
            target = "https://" + target;

        if (Text.Norm(keyword) is "plik" or "apka" or "okna" &&
            Text.Norm(_editing?.Keyword ?? "") != Text.Norm(keyword) &&
            MessageBox.Show(this, $"Skrót „{keyword}” przejmie tę nazwę wyszukiwania. Zapisać?",
                "Nova", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        if (_editing != null) Settings.Current.Shortcuts.Remove(_editing);
        Settings.Current.Shortcuts.Add(new Shortcut { Keyword = keyword, Target = target, Name = name });
        ResetShortcutForm();
        Settings.Save();
    }

    private void OnEditShortcut(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not Shortcut s) return;
        _editing = s;
        CutKeyword.Text = s.Keyword;
        CutName.Text = s.Name;
        CutTarget.Text = s.Target;
        ShortcutFormTitle.Text = $"Edytuj skrót „{s.Keyword}”";
        CutSave.Content = "Zapisz";
        CutCancel.Visibility = Visibility.Visible;
        CutKeyword.Focus();
    }

    private void OnCancelShortcut(object sender, RoutedEventArgs e) => ResetShortcutForm();

    private void ResetShortcutForm()
    {
        _editing = null;
        CutKeyword.Clear();
        CutName.Clear();
        CutTarget.Clear();
        CutError.Visibility = Visibility.Collapsed;
        ShortcutFormTitle.Text = "Nowy skrót";
        CutSave.Content = "Dodaj";
        CutCancel.Visibility = Visibility.Collapsed;
    }

    private void OnRemoveShortcut(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not Shortcut s) return;
        Settings.Current.Shortcuts.Remove(s);
        if (_editing == s) ResetShortcutForm();
        Settings.Save();
    }

    private void OnExportShortcuts(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "nova-skroty.json" };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(picker.FileName, JsonSerializer.Serialize(Settings.Current.Shortcuts,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Eksport skrótów"); }
    }

    private void OnImportShortcuts(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog { Filter = "JSON (*.json)|*.json" };
        if (picker.ShowDialog(this) != true) return;

        try
        {
            using var stream = File.OpenRead(picker.FileName);
            if (stream.Length > 1024 * 1024) throw new InvalidDataException("Plik skrótów przekracza 1 MB.");
            var shortcuts = JsonSerializer.Deserialize<List<Shortcut>>(stream)
                ?? throw new InvalidDataException("Plik nie zawiera listy skrótów.");
            var used = Settings.Current.Shortcuts.Select(s => Text.Norm(s.Keyword)).ToHashSet();
            var dialog = new SelectionWindow("Import skrótów") { Owner = this };
            foreach (var shortcut in shortcuts)
            {
                if (shortcut?.Keyword is not { } keyword || string.IsNullOrWhiteSpace(shortcut.Target) ||
                    keyword.Trim().Length == 0 || keyword.Trim().Any(char.IsWhiteSpace)) continue;
                shortcut.Keyword = keyword.Trim().ToLowerInvariant();
                shortcut.Name ??= "";
                shortcut.Target = shortcut.Target.Trim();
                var key = Text.Norm(shortcut.Keyword);
                bool conflict = !used.Add(key);
                bool reserved = key is "plik" or "apka" or "okna";
                var target = shortcut.Target;
                bool missing = !target.StartsWith('>') && Path.IsPathFullyQualified(target.Trim('"')) &&
                    !File.Exists(target.Trim('"')) && !Directory.Exists(target.Trim('"'));
                string hint = conflict ? " (konflikt nazwy)" : reserved ? " (nazwa zakresu wyszukiwania)" :
                    missing ? " (brak celu na tym komputerze)" : "";
                dialog.Add(shortcut, hint, !conflict && !missing && !reserved, !conflict);
            }
            if (dialog.ShowDialog() != true) return;
            Settings.Current.Shortcuts.AddRange(dialog.Selected);
            Settings.Save();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Import skrótów"); }
    }

    private void OnBrowseShortcut(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Plik albo program dla skrótu" };
        if (dialog.ShowDialog(this) == true) CutTarget.Text = dialog.FileName;
    }

    private static T? FindParent<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null && d is not T) d = VisualTreeHelper.GetParent(d);
        return d as T;
    }

    // -------------------------------------------------------------- general

    private void BuildHotkeys()
    {
        foreach (var (id, _, label) in App.HotkeyOptions)
        {
            var chip = new RadioButton
            {
                Style = (Style)FindResource("Chip"),
                Content = label,
                Tag = id,
                IsChecked = id == Settings.Current.Hotkey,
            };
            chip.Checked += OnHotkeyChecked;
            HotkeyPanel.Children.Add(chip);
        }
        UpdateHotkeyStatus(true);
    }

    private void OnHotkeyChecked(object sender, RoutedEventArgs e)
    {
        var id = (string)((RadioButton)sender).Tag;
        if (id == Settings.Current.Hotkey) return;
        Settings.Current.Hotkey = id;
        Settings.Save();
        UpdateHotkeyStatus(_app.ApplyHotkey(id));
    }

    private void UpdateHotkeyStatus(bool ok)
    {
        var wanted = App.HotkeyOptions.FirstOrDefault(o => o.Id == Settings.Current.Hotkey).Label ?? "";
        ok = ok && wanted == _app.HotkeyLabel;
        HotkeyStatus.Text = ok
            ? $"Aktywny: {_app.HotkeyLabel}"
            : $"{wanted} jest zajęty przez inny program (np. PowerToys) — teraz działa: {_app.HotkeyLabel}";
        HotkeyStatus.Foreground = (Brush)FindResource(ok ? "Nova.TextDim" : "Nova.AccentText");
    }

    private void LoadToggles()
    {
        var s = Settings.Current;
        ShowFilesBox.IsChecked = s.ShowFiles;
        ShowCalcBox.IsChecked = s.ShowCalculator;
        ShowFxBox.IsChecked = s.ShowCurrency;
        ShowRecentBox.IsChecked = s.ShowRecent;
        ShowWebBox.IsChecked = s.ShowWebFallback;
        ShowUnitsBox.IsChecked = s.ShowUnits;
        ShowAppPathsBox.IsChecked = s.ShowAppPaths;
        LaunchMonitorBox.SelectedValue = s.LaunchMonitor;
        ShowWindowsBox.IsChecked = s.ShowWindows;
        ClipboardBox.IsChecked = s.ClipboardHistory;
        UpdatesBox.IsChecked = s.CheckUpdates;
        try { AutostartBox.IsChecked = Autostart.IsEnabled; } catch { /* ignore */ }
    }

    private void OnLaunchMonitorChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LaunchMonitorBox.SelectedValue is not string value || value == Settings.Current.LaunchMonitor) return;
        Settings.Current.LaunchMonitor = value;
        Settings.Save();
    }

    private void OnToggle(object sender, RoutedEventArgs e)
    {
        var s = Settings.Current;
        s.ShowFiles = ShowFilesBox.IsChecked == true;
        s.ShowCalculator = ShowCalcBox.IsChecked == true;
        s.ShowCurrency = ShowFxBox.IsChecked == true;
        s.ShowRecent = ShowRecentBox.IsChecked == true;
        s.ShowWebFallback = ShowWebBox.IsChecked == true;
        s.ShowUnits = ShowUnitsBox.IsChecked == true;
        s.ShowAppPaths = ShowAppPathsBox.IsChecked == true;
        s.ShowWindows = ShowWindowsBox.IsChecked == true;
        s.ClipboardHistory = ClipboardBox.IsChecked == true;
        if (!s.ClipboardHistory) ClipboardHistory.Clear();
        s.CheckUpdates = UpdatesBox.IsChecked == true;
        Settings.Save();
    }

    private void OnAutostart(object sender, RoutedEventArgs e)
    {
        try { Autostart.Set(AutostartBox.IsChecked == true); }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Nova", MessageBoxButton.OK, MessageBoxImage.Warning);
            LoadToggles();
        }
    }

    private void OnOpenData(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(AppPaths.DataDir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataDir}\"") { UseShellExecute = true });
    }

    private void OnClearHistory(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this, "Usunąć historię „Ostatnio używane” i ranking częstości? Przypięte zostaną.",
            "Nova", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Yes) _engine.Usage.Clear();
    }
}
