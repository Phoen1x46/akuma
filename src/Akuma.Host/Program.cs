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
#if !DEBUG
        // app\Akuma.exe was started by itself, without the launcher that asks for administrator rights and clears the environment
        if (!Environment.IsPrivilegedProcess && Environment.GetEnvironmentVariable("AKUMA_LAUNCHED") is null) return StartLauncher(args);
        Akuma.Core.Setup.WindowsFolders.SetVariables(); // before anything asks where a folder is
#endif
        // before the install window too: its errors also reach the user in Russian, not as the stock English dialog
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ErrorLog.Report(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ErrorLog.Write(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { ErrorLog.Write(e.Exception); e.SetObserved(); };
        ApplicationConfiguration.Initialize();
        JoinTaskbar();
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
            OfferWebView2("Для работы Akuma нужен компонент Microsoft Edge WebView2, установленный для всех пользователей этого ПК.\n\n" +
                "Скачай установщик с сайта Microsoft, нажми на него правой кнопкой → «Запуск от имени администратора», а потом снова открой Akuma.");
            return 1;
        }

        Application.Run(new MainForm(activate, startHidden: args.Contains(Akuma.Core.Setup.Autostart.TrayArgument)));
        return 0;
    }

    private static int StartLauncher(string[] args)
    {
        var launcher = Akuma.Core.Setup.Installer.LauncherOf(Environment.ProcessPath!);
        if (launcher == Environment.ProcessPath)
        {
            MessageBox.Show("Эту программу запускает Akuma.exe из папки выше, но его там нет. Распакуй архив целиком и запусти его.", "Akuma",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
        var start = new System.Diagnostics.ProcessStartInfo(launcher) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(launcher)! };
        foreach (var a in args) start.ArgumentList.Add(a);
        try { System.Diagnostics.Process.Start(start)?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { return 1; } // the user said «Нет» to Windows
        return 0;
    }

    /// <summary>
    /// The window belongs to app\Akuma.exe, but shortcuts and pinned icons lead to Akuma.exe above it. Under the name Windows
    /// itself gives that file, the window joins them on the taskbar instead of standing next to them as another program.
    /// </summary>
    private static void JoinTaskbar()
    {
        if (Akuma.Core.Setup.Installer.IsInstalledCopy(Environment.ProcessPath!, Akuma.Core.Setup.SetupPaths.Machine()))
            SetCurrentProcessExplicitAppUserModelID(@"{6D809377-6AF0-444B-8957-A3773F02200E}\Akuma\Akuma.exe"); // {…} is Program Files
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string id);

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
        var folder = WebViewRuntime.Folder();
        if (folder is null && Environment.IsPrivilegedProcess) return false;
        try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString(folder)); }
        catch (WebView2RuntimeNotFoundException) { return false; }
    }
}
