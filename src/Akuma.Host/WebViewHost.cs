using Akuma.Core.Bridge;
using Akuma.Core.Hosting;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Akuma.Host;

/// <summary>
/// Owns the WebView2 control. It is fully destroyed when the window hides to the tray
/// (so the browser processes exit and free memory) and recreated when the window shows again.
/// </summary>
internal sealed class WebViewHost
{
    // An ordinary user folder on purpose, not the admin-only data folder: Akuma is elevated, but the Edge runtime (seen with 159)
    // drops administrator rights from its browser process. That process could not open an admin-only profile and showed
    // «Не удалось создать каталог данных» on every start. It holds only interface settings (theme, animations, last tab).
    private static readonly string UserDataFolder = Path.Combine(DataFolder.Old, "WebView2");

    // only our own embedded files, no network, no eval; inline styles are set by the animation library
    private const string Csp = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
                               "img-src 'self' data:; font-src 'self' data:; connect-src 'self'; " +
                               "object-src 'none'; base-uri 'none'; frame-src 'none'";

    private readonly Control _parent;
    private readonly BridgeRouter _router;
    private CoreWebView2Environment? _env;
    private string? _runtime; // the folder _env was made for
    private WebView2? _view;
    private bool _creating;
    private bool _navigatedOnce;

    public WebViewHost(Control parent, BridgeRouter router)
    {
        _parent = parent;
        _router = router;
    }

    /// <summary>The browser or page process died (e.g. a GPU driver reset during a game). The owner recreates the view.</summary>
    public event Action? Crashed;

    public bool IsAlive => _view?.CoreWebView2 is not null;

    /// <summary>Creates the view. Throws if WebView2 cannot start or is too old for the features Akuma uses.</summary>
    public async Task CreateAsync()
    {
        if (_view is not null || _creating) return;
        _creating = true;
        WebView2? view = null;
        try
        {
            // Edge updates itself while Akuma sits in the tray for days, and the folder of the old version goes
            if (_env is null || (_runtime is not null && !WebViewRuntime.Works(_runtime)))
            {
                _runtime = WebViewRuntime.Folder();
                if (_runtime is null && Environment.IsPrivilegedProcess) throw new WebView2RuntimeNotFoundException(); // as at start
                _env = await CoreWebView2Environment.CreateAsync(_runtime, UserDataFolder);
            }
            view = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = _parent.BackColor,
            };
            _parent.Controls.Add(view);
            await view.EnsureCoreWebView2Async(_env);
            if (!_parent.Visible) // hidden to the tray while starting: do not keep a browser alive there
            {
                Discard(view);
                return;
            }
            Configure(view.CoreWebView2);
            _view = view;
            // ?warm=1: the window is coming back from the tray, the startup splash is not played again
            view.CoreWebView2.Navigate(UiPaths.Origin + (_navigatedOnce ? "index.html?warm=1" : "index.html"));
            _navigatedOnce = true;
        }
        catch
        {
            if (view is not null && _view != view) Discard(view);
            throw;
        }
        finally
        {
            _creating = false;
        }
    }

    public void Destroy()
    {
        if (_view is null) return;
        var view = _view;
        _view = null;
        Discard(view);
    }

    public void SetBackground(Color color)
    {
        if (_view is not null) _view.DefaultBackgroundColor = color;
    }

    public void Post(string json)
    {
        try { _view?.CoreWebView2?.PostWebMessageAsString(json); }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException or System.Runtime.InteropServices.COMException) { }
    }

    private void Discard(WebView2 view)
    {
        _parent.Controls.Remove(view);
        view.Dispose();
    }

    private void Configure(CoreWebView2 core)
    {
        var s = core.Settings;
        s.IsNonClientRegionSupportEnabled = true; // CSS app-region: drag (needs a recent runtime; throws on an old one)
        s.AreDefaultContextMenusEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsPinchZoomEnabled = false;
        s.IsSwipeNavigationEnabled = false;
#if DEBUG
        s.AreDevToolsEnabled = true;
        s.AreBrowserAcceleratorKeysEnabled = true;
#else
        s.AreDevToolsEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
#endif

        core.AddWebResourceRequestedFilter(UiPaths.Origin + "*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            var name = UiPaths.ToResource(e.Request.Uri);
            var stream = name is null ? null : UiResources.Open(name);
            e.Response = stream is null
                ? _env!.CreateWebResourceResponse(null, 404, "Not Found", "")
                : _env!.CreateWebResourceResponse(stream, 200, "OK",
                    $"Content-Type: {UiPaths.ContentType(name!)}\r\nCache-Control: no-cache\r\nContent-Security-Policy: {Csp}");
        };

        // never leave the app: external links go to the default browser
        core.NavigationStarting += (_, e) =>
        {
            if (UiPaths.IsAppUrl(e.Uri)) return;
            e.Cancel = true;
            Shell.OpenUrl(e.Uri);
        };
        core.FrameNavigationStarting += (_, e) =>
        {
            if (!UiPaths.IsAppUrl(e.Uri)) e.Cancel = true;
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            Shell.OpenUrl(e.Uri);
        };

        core.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited
                or CoreWebView2ProcessFailedKind.RenderProcessExited
                or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
            {
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) _env = null;
                _parent.BeginInvoke(() => Crashed?.Invoke());
            }
        };

        core.WebMessageReceived += async (_, e) =>
        {
            if (!UiPaths.IsAppUrl(e.Source)) return; // only our own page may call the host
            string request;
            try { request = e.TryGetWebMessageAsString(); }
            catch (ArgumentException) { return; }
            var response = await _router.HandleAsync(request);
            if (!ReferenceEquals(_view?.CoreWebView2, core)) return; // the page was closed (tray) while the call ran
            try { core.PostWebMessageAsString(response); }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or System.Runtime.InteropServices.COMException) { }
        };
    }
}
