using System.Windows;
using System.Windows.Controls;
using Nova.Core;

namespace Nova;

internal sealed class SelectionWindow : Window
{
    private readonly StackPanel _entries = new();

    public SelectionWindow(string title)
    {
        Title = title;
        Width = 580;
        Height = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new DockPanel { Margin = new Thickness(14) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Anuluj", IsCancel = true, Padding = new Thickness(10, 4, 10, 4) };
        var import = new Button { Content = "Importuj wybrane", IsDefault = true, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(8, 0, 0, 0) };
        import.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(import);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(new ScrollViewer { Content = _entries, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = panel;
    }

    public IEnumerable<Shortcut> Selected => _entries.Children.OfType<CheckBox>()
        .Where(box => box.IsChecked == true).Select(box => (Shortcut)box.Tag);

    public void Add(Shortcut shortcut, string hint, bool selected, bool enabled)
    {
        _entries.Children.Add(new CheckBox
        {
            Tag = shortcut,
            Content = new TextBlock { Text = $"{shortcut.Keyword} → {shortcut.Target}{hint}", TextWrapping = TextWrapping.Wrap },
            IsChecked = selected,
            IsEnabled = enabled,
            Margin = new Thickness(0, 0, 0, 8),
        });
    }
}