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

        Settings.Load();
        Themes.Apply(Themes.Get(Settings.Current.Theme));

        var fx = new CurrencyService();
        _engine = new SearchEngine(UsageStore.Load(), fx);
        _engine.ReloadRequested += () => _ = _engine.ReloadAppsAsync();
        _engine.QuitRequested += Quit;
        _engine.SettingsRequested += OpenSettings;

        _window = new MainWindow(_engine);
        HookHotkey(_window.Handle);
        CreateTray();
        ApplyHotkey(Settings.Current.Hotkey);
        Themes.Applied += () => { if (_tray != null) _tray.Icon = CreateIcon(); };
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
        else if (e.Args.Contains("--settings"))
        {
            _engine.AppsLoaded += () => Dispatcher.BeginInvoke(OpenSettings);
        }
        else if (!autostart)
        {
            _tray!.ShowBalloonTip(3000, "Nova działa w tle",
                $"Naciśnij {_hotkeyLabel}, aby otworzyć wyszukiwarkę.", Forms.ToolTipIcon.None);
            _window.ShowLauncher();
        }
    }

    // ------------------------------------------------------------------ hotkey

    public static readonly (string Id, uint Mods, string Label)[] HotkeyOptions =
    [
        ("alt", Native.MOD_ALT, "Alt+Spacja"),
        ("ctrlalt", Native.MOD_CONTROL | Native.MOD_ALT, "Ctrl+Alt+Spacja"),
        ("ctrl", Native.MOD_CONTROL, "Ctrl+Spacja"),
        ("shiftalt", Native.MOD_SHIFT | Native.MOD_ALT, "Shift+Alt+Spacja"),
    ];

    public string HotkeyLabel => _hotkeyLabel;

    /// <summary>
    /// Registers the preferred shortcut; when another program holds it, falls back to the others.
    /// Returns true when exactly the preferred one is active.
    /// </summary>
    public bool ApplyHotkey(string preferred)
    {
        if (_window == null) return false;
        var hwnd = _window.Handle;
        Native.UnregisterHotKey(hwnd, HotkeyId);

        var order = HotkeyOptions.Where(o => o.Id == preferred).Concat(HotkeyOptions.Where(o => o.Id != preferred));
        string? active = null;
        foreach (var (id, mods, label) in order)
        {
            if (Native.RegisterHotKey(hwnd, HotkeyId, mods | Native.MOD_NOREPEAT, Native.VK_SPACE))
            {
                _hotkeyLabel = label;
                active = id;
                break;
            }
        }
        if (active == null) _hotkeyLabel = "ikonę w zasobniku";
        Log.Write($"Hotkey: {_hotkeyLabel}");

        if (_tray != null)
        {
            _tray.Text = $"Nova — {_hotkeyLabel}";
            _tray.ContextMenuStrip!.Items[0].Text = $"Otwórz ({_hotkeyLabel})";
        }
        return active == preferred;
    }

    private void HookHotkey(IntPtr hwnd)
    {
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
        menu.Items.Add("Ustawienia…", null, (_, _) => OpenSettings());
        menu.Items.Add("Odśwież listę aplikacji", null, (_, _) => _ = _engine?.ReloadAppsAsync());

        var autostartItem = new Forms.ToolStripMenuItem("Uruchamiaj z Windows");
        autostartItem.Click += (_, _) =>
        {
            try { Autostart.Set(!autostartItem.Checked); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Nova"); }
        };
        menu.Opening += (_, _) =>
        {
            try { autostartItem.Checked = Autostart.IsEnabled; } catch { /* ignore */ }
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

    // ---------------------------------------------------------------- settings

    private SettingsWindow? _settingsWindow;

    private void OpenSettings()
    {
        if (_engine == null) return;
        _window?.HideLauncher();
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow(_engine, this);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(_settingsWindow).Handle);
    }

    /// <summary>Draws the app icon in the theme's colors: gradient rounded square with a magnifier.</summary>
    private static Drawing.Icon CreateIcon()
    {
        var theme = Themes.Current;
        var dark = Themes.Mix(theme.Accent, System.Windows.Media.Colors.Black, 0.35);
        var light = theme.Light ? Themes.Mix(theme.Accent, System.Windows.Media.Colors.White, 0.35) : theme.AccentSoft;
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
                Drawing.Color.FromArgb(dark.R, dark.G, dark.B), Drawing.Color.FromArgb(light.R, light.G, light.B));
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
