using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Nova;

internal sealed class FilePreviewWindow : Window
{
    private static bool IsImage(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif";

    public static bool CanPreview(string path) => IsImage(path) || Path.GetExtension(path).ToLowerInvariant() is
        ".txt" or ".md" or ".log" or ".csv" or ".tsv" or ".json" or ".xml" or ".yaml" or ".yml" or ".ini";

    public FilePreviewWindow(string path)
    {
        Title = Path.GetFileName(path);
        Width = 700;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };

        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (IsImage(path))
        {
            if (stream.Length > 20 * 1024 * 1024) throw new IOException("Obraz przekracza limit podglądu (20 MB).");
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 1280;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            Content = new Image { Source = bitmap, Stretch = Stretch.Uniform, Margin = new Thickness(12) };
            return;
        }

        using var reader = new StreamReader(stream);
        var buffer = new char[64 * 1024];
        int count = reader.ReadBlock(buffer, 0, buffer.Length);
        Content = new TextBox
        {
            Text = new string(buffer, 0, count) + (reader.Peek() >= 0 ? "\n\n[Podgląd skrócony]" : ""),
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(10),
        };
    }
}