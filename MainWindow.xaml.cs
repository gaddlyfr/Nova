using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Nova.Core;
using Forms = System.Windows.Forms;

namespace Nova;

public partial class MainWindow : Window
{
    private readonly SearchEngine _engine;
    private readonly ObservableCollection<ResultItem> _results = [];
    private CancellationTokenSource? _fileCts;
    private ResultItem? _lastSelected;

    public MainWindow(SearchEngine engine)
    {
        InitializeComponent();
        _engine = engine;
        ResultsList.ItemsSource = _results;
        Deactivated += (_, _) => HideLauncher();
        _engine.AppsLoaded += () => { if (IsVisible) Refresh(); };
        Settings.Changed += () => { if (IsVisible) Refresh(); };
    }

    public IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

    // ------------------------------------------------------------ show / hide

    public void Toggle()
    {
        if (IsVisible && !_hidePending) HideLauncher();
        else ShowLauncher();
    }

    public void ShowLauncher()
    {
        // A finished animation keeps holding Opacity=1, so it must be removed before resetting to 0 —
        // otherwise the window pops up fully visible with the previous frame and then fades in again (flicker).
        _hidePending = false;
        Root.BeginAnimation(OpacityProperty, null);
        Root.Opacity = 0;

        // Build the content and size the window before it becomes visible.
        Refresh();
        UpdateLayout();
        PositionOnActiveScreen();

        Show();
        Activate();
        Native.SetForegroundWindow(Handle);
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);

        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
    }

    public void ShowWithQuery(string query)
    {
        ShowLauncher();
        SearchBox.Text = query;
        SearchBox.CaretIndex = query.Length;
    }

    public void HideLauncher()
    {
        if (!IsVisible) return;
        if (_hidePending) return;
        _fileCts?.Cancel();

        // A layered (transparent) window keeps its last rendered frame and shows it for a moment on the next Show().
        // So first render an invisible, empty frame and only then hide the window.
        Root.BeginAnimation(OpacityProperty, null);
        Root.Opacity = 0;
        SearchBox.Clear();
        _hidePending = true;

        int frames = 0;
        void OnFrame(object? s, EventArgs e)
        {
            if (_hidePending && ++frames < 3) return;
            CompositionTarget.Rendering -= OnFrame;
            if (!_hidePending) return; // shown again in the meantime
            _hidePending = false;
            Hide();
        }
        CompositionTarget.Rendering += OnFrame;
    }

    private bool _hidePending;

    private void PositionOnActiveScreen()
    {
        var area = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea; // device pixels
        var source = HwndSource.FromHwnd(Handle);
        double scale = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;

        double left = area.Left * scale, top = area.Top * scale;
        double width = area.Width * scale, height = area.Height * scale;

        Left = left + (width - Width) / 2;
        Top = top + height * 0.18;
    }

    // ----------------------------------------------------------------- search

    private void OnTextChanged(object sender, TextChangedEventArgs e) => Refresh();

    private async void Refresh()
    {
        var query = SearchBox.Text;
        Placeholder.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        _results.Clear();
        foreach (var item in _engine.Query(query))
        {
            _results.Add(item);
            item.EnsureIcon();
        }
        SelectIndex(0);
        UpdateChrome(query);

        _fileCts?.Cancel();
        if (!SearchEngine.ShouldSearchFiles(query)) return;

        var cts = _fileCts = new CancellationTokenSource();
        try
        {
            await Task.Delay(160, cts.Token);
            var files = await _engine.SearchFilesAsync(query, cts.Token);
            if (cts.IsCancellationRequested || files.Count == 0) return;

            bool onlyFallbackSelected = ResultsList.SelectedItem is ResultItem { IsFallback: true };
            int insertAt = _results.Count;
            for (int i = 0; i < _results.Count; i++)
                if (_results[i].IsFallback) { insertAt = i; break; }

            foreach (var f in files)
            {
                if (_results.Any(r => r.Id == f.Id)) continue;
                _results.Insert(insertAt++, f);
                f.EnsureIcon();
            }
            if (ResultsList.SelectedIndex < 0 || onlyFallbackSelected) SelectIndex(0);
            UpdateChrome(query);
        }
        catch (OperationCanceledException) { }
    }

    private void UpdateChrome(string query)
    {
        bool any = _results.Count > 0;
        ResultsList.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        Divider.Visibility = any ? Visibility.Visible : Visibility.Collapsed;

        if (query.Length == 0)
            StatusText.Text = !any ? $"Nova · {_engine.AppCount} aplikacji · wpisz „settings”, by zmienić motyw"
                : _results.Any(r => r.Pinned) ? "Przypięte i ostatnio używane" : "Ostatnio używane";
        else
            StatusText.Text = PluralResults(_results.Count(r => !r.IsFallback));
    }

    private static string PluralResults(int n)
    {
        if (n == 0) return "Brak wyników";
        if (n == 1) return "1 wynik";
        int mod10 = n % 10, mod100 = n % 100;
        return mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14 ? $"{n} wyniki" : $"{n} wyników";
    }

    private void SelectIndex(int index)
    {
        if (_results.Count == 0) return;
        index = Math.Clamp(index, 0, _results.Count - 1);
        ResultsList.SelectedIndex = index;
        ResultsList.ScrollIntoView(_results[index]);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _lastSelected?.Disarm();
        _lastSelected = ResultsList.SelectedItem as ResultItem;
    }

    // --------------------------------------------------------------- keyboard

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        switch (e.Key)
        {
            case Key.Down:
                SelectIndex(ResultsList.SelectedIndex + 1 >= _results.Count ? 0 : ResultsList.SelectedIndex + 1);
                e.Handled = true;
                break;
            case Key.Up:
                SelectIndex(ResultsList.SelectedIndex - 1 < 0 ? _results.Count - 1 : ResultsList.SelectedIndex - 1);
                e.Handled = true;
                break;
            case Key.PageDown:
                SelectIndex(ResultsList.SelectedIndex + 5);
                e.Handled = true;
                break;
            case Key.PageUp:
                SelectIndex(ResultsList.SelectedIndex - 5);
                e.Handled = true;
                break;
            case Key.Enter:
                Run(ResultsList.SelectedItem as ResultItem, revealInFolder: ctrl);
                e.Handled = true;
                break;
            case Key.Escape:
                if (SearchBox.Text.Length > 0) SearchBox.Clear();
                else HideLauncher();
                e.Handled = true;
                break;
            case Key.P when ctrl:
                if (ResultsList.SelectedItem is ResultItem { CanPin: true } toPin)
                {
                    bool pinned = Settings.Current.TogglePin(toPin.Id, toPin.Title);
                    Refresh();
                    StatusText.Text = pinned ? $"Przypięto: {toPin.Title}" : $"Odpięto: {toPin.Title}";
                }
                e.Handled = true;
                break;
            case Key.H when ctrl:
                if (ResultsList.SelectedItem is ResultItem { CanPin: true } toHide)
                {
                    int index = ResultsList.SelectedIndex;
                    Settings.Current.Hide(toHide.Id, toHide.Title);
                    Refresh();
                    SelectIndex(index);
                    StatusText.Text = $"Ukryto: {toHide.Title} (przywrócisz w ustawieniach → Wyjątki)";
                }
                e.Handled = true;
                break;
            case Key.Delete when ctrl && SearchBox.Text.Length == 0:
                // Ctrl+Delete on "recently used" removes the entry from history
                if (ResultsList.SelectedItem is ResultItem r)
                {
                    _engine.Usage.Forget(r.Id);
                    Refresh();
                }
                e.Handled = true;
                break;
        }
    }

    private void OnResultClicked(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is ResultItem item)
        {
            ResultsList.SelectedItem = item;
            Run(item, revealInFolder: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        }
    }

    private void Run(ResultItem? item, bool revealInFolder)
    {
        if (item == null) return;

        if (revealInFolder)
        {
            if (item.OpenLocation == null) return;
            HideLauncher();
            Try(item.OpenLocation);
            return;
        }

        if (item.RequiresConfirm && !item.Armed)
        {
            item.Arm();
            return;
        }

        HideLauncher();
        if (Try(item.Execute) && item.TrackUsage)
            _engine.Usage.Bump(item.Id);
    }

    private static bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Nova", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }
}
