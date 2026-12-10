using System.Windows;
using System.Windows.Controls;
using Nova.Core;

namespace Nova;

internal sealed class ReminderTimeWindow : Window
{
    public ReminderTimeWindow(Reminder reminder)
    {
        Title = "Zmień termin";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var panel = new StackPanel { Margin = new Thickness(18), Width = 320 };
        panel.Children.Add(new TextBlock { Text = reminder.Text, TextWrapping = TextWrapping.Wrap });
        var label = new Label { Content = "Nowy termin, np. 20m lub 18:30" };
        var input = new TextBox { Text = reminder.Due.ToString("HH:mm") };
        label.Target = input;
        panel.Children.Add(label);
        panel.Children.Add(input);

        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(error);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Anuluj", IsCancel = true, Padding = new Thickness(10, 4, 10, 4) };
        var save = new Button { Content = "Zapisz", IsDefault = true, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(8, 0, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        panel.Children.Add(buttons);
        Content = panel;

        save.Click += (_, _) =>
        {
            if (!Reminders.TryParse(input.Text, out var due, out var extra) || extra.Length > 0)
            {
                error.Text = "Wpisz czas względny lub godzinę, np. 20m lub 18:30.";
                return;
            }

            try
            {
                Reminders.Reschedule(reminder.Id, due);
                DialogResult = true;
            }
            catch (Exception ex)
            {
                error.Text = ex.Message;
            }
        };
        Loaded += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };
    }
}