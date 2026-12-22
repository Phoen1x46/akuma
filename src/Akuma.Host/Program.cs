using Microsoft.Web.WebView2.Core;

namespace Akuma.Host;

internal static class Program
{
    internal const string InstanceMutex = @"Local\Akuma.SingleInstance";
    private const string ActivateEvent = @"Local\Akuma.Activate";
    internal const string WebView2Page = "https://developer.microsoft.com/microsoft-edge/webview2/";

    [STAThread]
    private static int Main(string[] args)
    {
        // before the install window too: its errors also reach the user in Russian, not as the stock English dialog
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ErrorLog.Report(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ErrorLog.Write(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { ErrorLog.Write(e.Exception); e.SetObserved(); };
        ApplicationConfiguration.Initialize();
        WebViewLoader.Prepare();
        if (args.Contains("--uninstall")) return SetupFlow.Uninstall();
#if DEBUG
        // development builds never offer to install; these show the windows without doing anything (for screenshots)
        if (args.Contains("--setup-preview"))
        {
            SetupFlow.OfferInstall(preview: true);
            return 0;
        }
        if (args.Contains("--uninstall-preview")) return SetupFlow.Uninstall(preview: true);
#else
        if (SetupFlow.OfferInstall()) return 0; // installed (or already installed) and started from Program Files
#endif

        // made before the mutex: a second start always finds it, and the signal waits until the first Akuma can answer
        using var activate = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEvent);
        using var mutex = new Mutex(initiallyOwned: true, InstanceMutex, out var isFirst);
        if (!isFirst)
        {
            // another Akuma is running (maybe hidden in the tray): ask it to show itself and quit
            activate.Set();
            return 0;
        }


        if (!WebView2Available())
        {
            OfferWebView2("Для работы Akuma нужен компонент Microsoft Edge WebView2.");
            return 1;
        }

        Application.Run(new MainForm(activate, startHidden: args.Contains(Akuma.Core.Setup.Autostart.TrayArgument)));
        return 0;
    }

    /// <summary>Russian explanation plus a link to Microsoft's official WebView2 page.</summary>
    internal static void OfferWebView2(string problem)
    {
        var answer = MessageBox.Show(problem + "\n\nОткрыть страницу загрузки WebView2 на сайте Microsoft?",
            "Akuma", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (answer == DialogResult.Yes) Shell.OpenUrl(WebView2Page);
    }

    private static bool WebView2Available()
    {
        try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
        catch (WebView2RuntimeNotFoundException) { return false; }
    }
}
