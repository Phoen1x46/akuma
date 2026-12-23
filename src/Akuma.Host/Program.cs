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
        // %ProgramData% is found through %SystemDrive%, which an ordinary program can change for the user
        Environment.SetEnvironmentVariable("SystemDrive", Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\'));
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
            // the task at sign-in found Akuma already open: nothing to do, and no reason to bring its window up
            if (args.Contains(Akuma.Core.Setup.Autostart.TrayArgument)) return 0;
            if (!TakeOver(activate, mutex)) return 0;
        }


        if (!WebView2Available())
        {
            OfferWebView2("Для работы Akuma нужен компонент Microsoft Edge WebView2.");
            return 1;
        }

        Application.Run(new MainForm(activate, startHidden: args.Contains(Akuma.Core.Setup.Autostart.TrayArgument)));
        return 0;
    }

    /// <summary>
    /// Another Akuma is running (maybe hidden in the tray): asks it to show itself. True when nobody answered and it has ended —
    /// it was saving a match on its way out — so this copy starts instead of quietly doing nothing.
    /// </summary>
    private static bool TakeOver(EventWaitHandle activate, Mutex mutex)
    {
        AllowSetForegroundWindow(-1); // this start has the user's click; the running copy needs it to come to the front
        for (int i = 0; i < 20; i++)
        {
            activate.Set();
            Thread.Sleep(1000);
            if (!activate.WaitOne(0)) return false; // heard
            try { if (mutex.WaitOne(0)) return true; }
            catch (AbandonedMutexException) { return true; }
        }
        activate.Set();
        return false;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);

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
