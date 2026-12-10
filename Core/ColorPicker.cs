using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Nova.Core;

internal static class ColorPicker
{
    public static void Show()
    {
        var overlays = new List<Forms.Form>();
        var captures = new List<Drawing.Bitmap>();
        string? selected = null;

        void CloseOverlays()
        {
            foreach (var overlay in overlays)
                if (overlay.Visible) overlay.Hide();
        }

        try
        {
            foreach (var screen in Forms.Screen.AllScreens)
            {
                var bounds = screen.Bounds;
                var bitmap = new Drawing.Bitmap(bounds.Width, bounds.Height);
                captures.Add(bitmap);
                using (var graphics = Drawing.Graphics.FromImage(bitmap))
                    graphics.CopyFromScreen(bounds.Location, Drawing.Point.Empty, bounds.Size);

                var overlay = new Forms.Form
                {
                    Bounds = bounds,
                    StartPosition = Forms.FormStartPosition.Manual,
                    AutoScaleMode = Forms.AutoScaleMode.None,
                    FormBorderStyle = Forms.FormBorderStyle.None,
                    ShowInTaskbar = false,
                    TopMost = true,
                    KeyPreview = true,
                    Cursor = Forms.Cursors.Cross,
                    BackgroundImage = bitmap,
                    BackgroundImageLayout = Forms.ImageLayout.Stretch,
                };
                overlays.Add(overlay);
                overlay.KeyDown += (_, e) =>
                {
                    if (e.KeyCode == Forms.Keys.Escape) CloseOverlays();
                };
                overlay.MouseDown += (_, e) =>
                {
                    if (e.Button == Forms.MouseButtons.Left)
                    {
                        int x = Math.Clamp(e.X * bitmap.Width / overlay.ClientSize.Width, 0, bitmap.Width - 1);
                        int y = Math.Clamp(e.Y * bitmap.Height / overlay.ClientSize.Height, 0, bitmap.Height - 1);
                        var color = bitmap.GetPixel(x, y);
                        selected = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
                    }
                    CloseOverlays();
                };
            }

            if (overlays.Count == 0) return;
            var active = overlays.FirstOrDefault(form => form.Bounds.Contains(Forms.Cursor.Position)) ?? overlays[0];
            foreach (var overlay in overlays)
                if (overlay != active) overlay.Show();
            active.ShowDialog();
        }
        finally
        {
            foreach (var overlay in overlays) overlay.Dispose();
            foreach (var bitmap in captures) bitmap.Dispose();
        }

        if (selected != null) Paster.Copy(selected);
    }
}