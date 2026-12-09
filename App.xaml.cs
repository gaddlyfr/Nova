using System.Drawing.Drawing2D;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Nova.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Nova;

public partial class App : Application
{
    private const string MutexName = "Nova.SingleInstance.v1";
    private const string ShowEventName = "Nova.Show.v1";
    private const int HotkeyId = 0x574C; // "WL"

    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private MainWindow? _window;
    private SearchEngine? _engine;
    private Forms.NotifyIcon? _tray;
    private string _hotkeyLabel = "Alt+Spacja";

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, MutexName, out bool isFirst);
        if (!isFirst)
        {
            // Already running — just ask the existing instance to show itself.
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { /* ignore */ }
            Shutdown();
            return;
        }

        base.OnStartup(e);
        AppPaths.MigrateLegacy();
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Write("Unhandled: " + args.Exception);
            args.Handled = true;
        };
        bool autostart = e.Args.Contains("--autostart");

        var fx = new CurrencyService();
        _engine = new SearchEngine(UsageStore.Load(), fx);
        _engine.ReloadRequested += () => _ = _engine.ReloadAppsAsync();
        _engine.QuitRequested += Quit;

        _window = new MainWindow(_engine);
        RegisterHotkey(_window.Handle);
        CreateTray();
        ListenForSecondInstance();

        _ = _engine.ReloadAppsAsync();
        _ = fx.InitAsync();

        // Refresh exchange rates every 6 hours.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        timer.Tick += (_, _) => _ = fx.RefreshAsync();
        timer.Start();

        int qi = Array.IndexOf(e.Args, "--query");
        if (qi >= 0 && qi + 1 < e.Args.Length)
        {
            // Debug helper: open with a prefilled query once apps are indexed.
            var q = e.Args[qi + 1];
            _engine.AppsLoaded += () => Dispatcher.BeginInvoke(() => _window.ShowWithQuery(q));
        }
        else if (!autostart)
        {
            _tray!.ShowBalloonTip(3000, "Nova działa w tle",
                $"Naciśnij {_hotkeyLabel}, aby otworzyć wyszukiwarkę.", Forms.ToolTipIcon.None);
            _window.ShowLauncher();
        }
    }

    // ------------------------------------------------------------------ hotkey

    private void RegisterHotkey(IntPtr hwnd)
    {
        var candidates = new (uint Mods, string Label)[]
        {
            (Native.MOD_ALT, "Alt+Spacja"),
            (Native.MOD_CONTROL | Native.MOD_ALT, "Ctrl+Alt+Spacja"),
        };

        bool ok = false;
        foreach (var (mods, label) in candidates)
        {
            if (Native.RegisterHotKey(hwnd, HotkeyId, mods | Native.MOD_NOREPEAT, Native.VK_SPACE))
            {
                _hotkeyLabel = label;
                ok = true;
                break;
            }
        }
        if (!ok) _hotkeyLabel = "ikonę w zasobniku";

        HwndSource.FromHwnd(hwnd)?.AddHook((IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg == Native.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                _window?.Toggle();
                handled = true;
            }
            return IntPtr.Zero;
        });
    }

    private void ListenForSecondInstance()
    {
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var t = new Thread(() =>
        {
            while (_showSignal.WaitOne())
                Dispatcher.BeginInvoke(() => _window?.ShowLauncher());
        }) { IsBackground = true, Name = "SecondInstanceListener" };
        t.Start();
    }

    // -------------------------------------------------------------------- tray

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add($"Otwórz ({_hotkeyLabel})", null, (_, _) => _window?.ShowLauncher());
        menu.Items.Add("Odśwież listę aplikacji", null, (_, _) => _ = _engine?.ReloadAppsAsync());

        var autostartItem = new Forms.ToolStripMenuItem("Uruchamiaj z Windows") { CheckOnClick = true };
        try { autostartItem.Checked = Autostart.IsEnabled; } catch { /* ignore */ }
        autostartItem.CheckedChanged += (_, _) =>
        {
            try { Autostart.Set(autostartItem.Checked); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Nova"); }
        };
        menu.Items.Add(autostartItem);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Zakończ", null, (_, _) => Quit());

        _tray = new Forms.NotifyIcon
        {
            Icon = CreateIcon(),
            Text = $"Nova — {_hotkeyLabel}",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left) _window?.Toggle();
        };
    }

    /// <summary>Draws the app icon: gradient rounded square with a magnifier.</summary>
    private static Drawing.Icon CreateIcon()
    {
        using var bmp = new Drawing.Bitmap(32, 32);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Drawing.Color.Transparent);

            using var path = new GraphicsPath();
            const float r = 9, x = 1, y = 1, w = 30, h = 30;
            path.AddArc(x, y, r, r, 180, 90);
            path.AddArc(x + w - r, y, r, r, 270, 90);
            path.AddArc(x + w - r, y + h - r, r, r, 0, 90);
            path.AddArc(x, y + h - r, r, r, 90, 90);
            path.CloseFigure();

            using var fill = new LinearGradientBrush(new Drawing.PointF(0, 0), new Drawing.PointF(32, 32),
                Drawing.Color.FromArgb(91, 33, 182), Drawing.Color.FromArgb(192, 132, 252));
            g.FillPath(fill, path);

            using var pen = new Drawing.Pen(Drawing.Color.White, 3.2f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            };
            g.DrawEllipse(pen, 8, 8, 12, 12);
            g.DrawLine(pen, 18.5f, 18.5f, 24, 24);
        }
        return Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    // ------------------------------------------------------------------- exit

    private void Quit()
    {
        if (_window != null) Native.UnregisterHotKey(_window.Handle, HotkeyId);
        if (_tray != null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
