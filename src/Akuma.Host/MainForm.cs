using Akuma.Core.Bridge;

namespace Akuma.Host;

internal sealed class MainForm : Form
{
    private const int ResizeBorder = 5;
    private static readonly Color Paper = Color.FromArgb(0xE9, 0xE8, 0xE6);
    private static readonly Color Night = Color.FromArgb(0x0B, 0x0A, 0x0C);

    private readonly BridgeRouter _router = new();
    private readonly WebViewHost _web;
    private readonly TrayController _tray;
    private RegisteredWaitHandle? _activateWait;
    private bool _exiting;
    private bool _startHidden;
    private bool _loaded;

    /// <summary>Raised when the window becomes visible to the user or hides to the tray.</summary>
    public event Action<bool>? ShownToUserChanged;

    public BridgeRouter Router => _router;
    public TrayController Tray => _tray;

    /// <summary>Started with Windows: only the tray icon and the game recorder, no window until the user asks for it.</summary>
    public bool StartedHidden { get; }

    public MainForm(EventWaitHandle activate, bool startHidden = false)
    {
        StartedHidden = _startHidden = startHidden;
        Text = "Akuma";
        Icon = LoadIcon();
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual; // sized and centered in OnLoad, once the monitor DPI is known
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Paper;

        _web = new WebViewHost(this, _router);
        _web.Crashed += () =>
        {
            _web.Destroy();
            UpdateShownToUser();
            if (Visible) _ = StartWebAsync();
        };
        _tray = new TrayController(Icon, ShowFromTray, ExitApp);
        HostApi.Register(_router, this);

        // a second launch signals this event: bring the existing window back. Listening starts with the handle,
        // so a launch during the start is answered as soon as the window can be shown, not lost
        HandleCreated += (_, _) => _activateWait ??= ThreadPool.RegisterWaitForSingleObject(activate,
            (_, _) => { if (IsHandleCreated) BeginInvoke(ShowFromTray); }, null, -1, executeOnlyOnce: false);

        Shown += async (_, _) => await StartWebAsync();
    }

    /// <summary>Creates the page; if WebView2 cannot start (too old, broken), explains it in Russian and exits.</summary>
    private async Task StartWebAsync()
    {
        try
        {
            await _web.CreateAsync();
            UpdateShownToUser();
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex);
            Hide();
            Program.OfferWebView2("Не удалось запустить встроенный браузер Microsoft Edge WebView2 — скорее всего, он устарел. " +
                                  "Обновите его и запустите Akuma снова.");
            ExitApp();
        }
    }

    /// <summary>Window frame colour behind the page (light paper or the dark demon theme).</summary>
    public void SetDark(bool dark)
    {
        BackColor = dark ? Night : Paper;
        _web.SetBackground(BackColor);
    }

    private volatile bool _shownToUser;

    public bool ShownToUser => _shownToUser;

    /// <summary>Visible, not minimized and the page is alive: only then is it worth sending live data.</summary>
    private void UpdateShownToUser()
    {
        var now = Visible && WindowState != FormWindowState.Minimized && _web.IsAlive;
        if (now == _shownToUser) return;
        _shownToUser = now;
        ShownToUserChanged?.Invoke(now);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!IsHandleCreated) return;
        // the resize border exists only in the normal state (Aero Snap can maximize without ToggleMaximize)
        if (WindowState != FormWindowState.Minimized)
            Padding = Fullscreen || WindowState == FormWindowState.Maximized ? Padding.Empty : new Padding(LogicalToDeviceUnits(ResizeBorder));
        UpdateShownToUser();
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        UpdateMaximizedBounds(); // the window may have been dragged to another monitor
    }

    /// <summary>Maximized = the monitor's working area (taskbar stays visible); MINMAXINFO wants it relative to the monitor.</summary>
    private void UpdateMaximizedBounds()
    {
        var screen = Screen.FromHandle(Handle);
        var wa = screen.WorkingArea;
        MaximizedBounds = new Rectangle(wa.X - screen.Bounds.X, wa.Y - screen.Bounds.Y, wa.Width, wa.Height);
    }

    protected override void SetVisibleCore(bool value)
    {
        if (_startHidden && value)
        {
            _startHidden = false; // Application.Run shows the form once: keep it hidden, but with a handle for BeginInvoke
            if (!IsHandleCreated) CreateHandle();
            value = false;
        }
        base.SetVisibleCore(value);
    }

    protected override void OnLoad(EventArgs e)
    {
        _loaded = true;
        base.OnLoad(e);
        // 1280×800 logical, but never larger than the monitor's working area (ultrawide at 175% is only ~775 px tall)
        // the minimum first: centring a size that the minimum then grows would push the window under the taskbar
        ApplyDpiLimits();
        PlaceOnScreen(Screen.FromHandle(Handle).WorkingArea);
    }

    private void PlaceOnScreen(Rectangle area)
    {
        int w = Math.Max(MinimumSize.Width, Math.Min(LogicalToDeviceUnits(1280), (int)(area.Width * 0.94)));
        int h = Math.Max(MinimumSize.Height, Math.Min(LogicalToDeviceUnits(800), (int)(area.Height * 0.94)));
        Bounds = new Rectangle(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2, w, h);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e); // moves/resizes to the suggested rectangle
        ApplyDpiLimits();
    }

    private void ApplyDpiLimits()
    {
        var area = Screen.FromHandle(Handle).WorkingArea;
        MinimumSize = new Size(Math.Min(LogicalToDeviceUnits(1100), area.Width), Math.Min(LogicalToDeviceUnits(700), area.Height));
        if (!Fullscreen && WindowState == FormWindowState.Normal) Padding = new Padding(LogicalToDeviceUnits(ResizeBorder));
        UpdateMaximizedBounds();
    }

    public void Post(string json)
    {
        if (InvokeRequired) BeginInvoke(() => _web.Post(json));
        else _web.Post(json);
    }

    public void HideToTray()
    {
        if (!Visible) return;
        Hide();
        _web.Destroy();
        _tray.HintHidden();
        UpdateShownToUser();
        // the page's bridge objects are garbage now: compact and hand the freed memory back to Windows
        BeginInvoke(() => GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true));
    }

    public async void ShowFromTray()
    {
        if (_exiting) return;
        var wasHidden = !Visible;
        // a monitor was unplugged meanwhile: Windows does not move a hidden window back into sight
        if (_loaded && !Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(Bounds))) PlaceOnScreen(Screen.PrimaryScreen!.WorkingArea);
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        if (wasHidden) await StartWebAsync();
        UpdateShownToUser();
    }

    public bool Fullscreen { get; private set; }
    private Rectangle _windowBounds;
    private bool _wasMaximized;

    public bool ToggleFullscreen()
    {
        if (!Fullscreen)
        {
            var screen = Screen.FromHandle(Handle);
            _wasMaximized = WindowState == FormWindowState.Maximized;
            _windowBounds = _wasMaximized ? RestoreBounds : Bounds;
            Fullscreen = true;
            WindowState = FormWindowState.Normal;
            Padding = Padding.Empty;
            Bounds = screen.Bounds;
        }
        else
        {
            Fullscreen = false;
            Bounds = _windowBounds;
            Padding = new Padding(LogicalToDeviceUnits(ResizeBorder));
            if (_wasMaximized) ToggleMaximize();
        }
        return Fullscreen;
    }

    public void ToggleMaximize()
    {
        if (WindowState == FormWindowState.Maximized)
        {
            WindowState = FormWindowState.Normal;
            Padding = new Padding(LogicalToDeviceUnits(ResizeBorder));
        }
        else
        {
            UpdateMaximizedBounds(); // do not cover the taskbar
            Padding = Padding.Empty;
            WindowState = FormWindowState.Maximized;
        }
    }

    public void ExitApp()
    {
        _exiting = true;
        _activateWait?.Unregister(null);
        _tray.Dispose();
        _web.Destroy();
        // a window that was never shown gets no FormClosed from Application.Exit: the recording must still be saved
        if (!_loaded) OnFormClosed(new FormClosedEventArgs(CloseReason.ApplicationExitCall));
        Application.Exit();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_exiting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true; // Alt+F4 / taskbar close keep Akuma watching from the tray
            HideToTray();
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _tray.Dispose(); // Windows shutdown or a bare WM_CLOSE: no ghost icon left in the tray
        base.OnFormClosed(e);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            const int CS_DROPSHADOW = 0x20000, WS_MINIMIZEBOX = 0x20000, WS_MAXIMIZEBOX = 0x10000, WS_SYSMENU = 0x80000;
            var cp = base.CreateParams;
            cp.ClassStyle |= CS_DROPSHADOW;
            // minimize/restore from the taskbar; maximize by double-clicking the title bar or Win+↑
            cp.Style |= WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU;
            return cp;
        }
    }

    /// <summary>What Akuma is busy with, said to Windows when it shuts down: a program without a visible window gets 5 s otherwise.</summary>
    public Func<string?>? ShutdownReason { get; set; }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool ShutdownBlockReasonCreate(IntPtr window, string reason);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShutdownBlockReasonDestroy(IntPtr window);

    protected override void WndProc(ref Message m)
    {
        const int WM_QUERYENDSESSION = 0x11, WM_ENDSESSION = 0x16;
        if (m.Msg == WM_QUERYENDSESSION && ShutdownReason?.Invoke() is { } reason) ShutdownBlockReasonCreate(Handle, reason);
        if (m.Msg == WM_ENDSESSION && m.WParam == IntPtr.Zero) ShutdownBlockReasonDestroy(Handle); // somebody cancelled the shutdown
        const int WM_NCHITTEST = 0x84, HTCLIENT = 1, WM_SYSCOMMAND = 0x112, SC_MAXIMIZE = 0xF030, SC_RESTORE = 0xF120;
        if (m.Msg == WM_SYSCOMMAND)
        {
            // system maximize (title double-click, Win+↑) goes through ToggleMaximize so the taskbar stays visible
            int cmd = (int)(m.WParam.ToInt64() & 0xFFF0);
            if (Fullscreen && cmd == SC_MAXIMIZE) return;
            if ((cmd == SC_MAXIMIZE && WindowState == FormWindowState.Normal)
                || (cmd == SC_RESTORE && WindowState == FormWindowState.Maximized))
            {
                ToggleMaximize();
                return;
            }
        }
        base.WndProc(ref m);
        if (Fullscreen || m.Msg != WM_NCHITTEST || WindowState != FormWindowState.Normal || (int)m.Result != HTCLIENT) return;

        var lp = m.LParam.ToInt64();
        var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
        int b = LogicalToDeviceUnits(ResizeBorder);
        bool left = p.X < b, right = p.X >= ClientSize.Width - b, top = p.Y < b, bottom = p.Y >= ClientSize.Height - b;
        int hit = (top, bottom, left, right) switch
        {
            (true, _, true, _) => 13,  // HTTOPLEFT
            (true, _, _, true) => 14,  // HTTOPRIGHT
            (_, true, true, _) => 16,  // HTBOTTOMLEFT
            (_, true, _, true) => 17,  // HTBOTTOMRIGHT
            (true, _, _, _) => 12,     // HTTOP
            (_, true, _, _) => 15,     // HTBOTTOM
            (_, _, true, _) => 10,     // HTLEFT
            (_, _, _, true) => 11,     // HTRIGHT
            _ => HTCLIENT,
        };
        m.Result = hit;
    }

    internal static Icon LoadIcon()
    {
        using var s = typeof(MainForm).Assembly.GetManifestResourceStream("akuma.ico");
        return s is null ? SystemIcons.Application : new Icon(s);
    }
}
