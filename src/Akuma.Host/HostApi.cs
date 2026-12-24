using Akuma.Core.Bridge;
using Akuma.Core.Games;
using Akuma.Core.SystemInfo;
using Akuma.Core.Telemetry;

namespace Akuma.Host;

/// <summary>Bridge methods implemented by the host window itself.</summary>
internal static class HostApi
{
    public sealed record GuardParams(string[] Names);
    public sealed record DarkParams(bool Dark);

    public static void Register(BridgeRouter router, MainForm form)
    {
        // %ProgramData%\Akuma\guard: writable only by administrators, so an ordinary program cannot rewrite the user's rules.
        var guardDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Akuma", "guard");
        var guards = Path.Combine(guardDir, "protected.json");
        string? guardProblem = null;
        bool guardsReady = false;
        try
        {
            Akuma.Core.Drivers.DownloadFolder.Prepare(guardDir);
            guardsReady = true;
            var old = Path.Combine(DataFolder.Old, "protected.json");   // 0.9.x kept the list in the user's profile
            // only on the very first run: later on, any program could plant that file and wipe the protection list with it.
            // It is left where it is: that folder may be a link by now, and an administrator would delete a file somewhere else
            if (DataFolder.FirstRun && !File.Exists(guards) && File.Exists(old))
            {
                try
                {
                    ProtectedNames.Load(old);
                    ProtectedNames.Save(guards, ProtectedNames.Current);
                }
                catch (InvalidOperationException ex) { ErrorLog.Write(ex); guardProblem = "Старый список защиты был повреждён — действуют стандартные правила."; }
            }
            try { ProtectedNames.Load(guards); }
            catch (InvalidOperationException ex)
            {
                ErrorLog.Write(ex);
                File.Move(guards, guards + ".broken", overwrite: true); // kept for the user, not silently overwritten by the next save
                guardProblem = ex.Message;
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex);
            guardProblem = "Папка списка защиты недоступна — действуют стандартные правила, изменения не сохранятся.";
        }
        router.Register("guards.list", () => Task.FromResult(new { names = ProtectedNames.Current, defaults = ProtectedNames.Defaults, locked = ProtectedNames.Locked, problem = guardProblem }));
        router.Register<GuardParams, System.Text.Json.JsonElement>("guards.save", p => Changes.Serial(() => guardsReady
            ? ProtectedNames.Save(guards, p.Names)
            : throw new InvalidOperationException("Список защиты сейчас нельзя сохранить: его папка недоступна.")));

        router.Register("window.minimize", () => { form.WindowState = FormWindowState.Minimized; return Done; });
        router.Register("window.toggleMaximize", () => { form.ToggleMaximize(); return Done; });
        router.Register("window.fullscreen", () => Task.FromResult(form.Fullscreen));
        router.Register("window.toggleFullscreen", () => Task.FromResult(form.ToggleFullscreen()));
        router.Register("window.hide", () => { form.BeginInvoke(form.HideToTray); return Done; });
        router.Register<DarkParams, bool>("window.setDark", p => { form.SetDark(p.Dark); return Done; });
        router.Register("app.exit", () => { form.BeginInvoke(form.ExitApp); return Done; });
        router.Register("app.info", () => Task.Run(SystemInfoReader.Read));
        // something the user should know once at start (an unfinished move of old data); null when all is well
        router.Register("app.notice", () => Task.FromResult(DataFolder.Problem ?? AppApi.OtherUserNotice));

        StartTelemetry(form);
        Games.GamesApi.Register(router, form);
        TweaksApi.Register(router);
        BackgroundApi.Register(router);
        DriversApi.Register(router, form);
        NvidiaApi.Register(router);
        HomeApi.Register(router);
        AppApi.Register(router);
    }

    /// <summary>telemetry.tick every second, but only while the window is on screen: hidden Akuma reads nothing.</summary>
    private static void StartTelemetry(MainForm form)
    {
        // every source on its own: a broken counter or driver costs only its own fields, never the whole Monitor
        var service = new Lazy<TelemetryService>(() => new TelemetryService(
            Try<ISystemSource>(() => new SystemSource()),
            Try(() => NvmlGpuSource.ForAdapter(SystemInfoReader.Read().Gpu)),
            Try<IGpuSource>(() => new PdhGpuSource(SystemInfoReader.Read().Gpu))));
        CancellationTokenSource? running = null;

        form.ShownToUserChanged += visible =>
        {
            running?.Cancel();
            running = null;
            if (!visible) return;
            running = new CancellationTokenSource();
            _ = PumpAsync(service, form, running.Token);
        };
    }

    private static async Task PumpAsync(Lazy<TelemetryService> service, MainForm form, CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stop))
            {
                try
                {
                    var snapshot = await Task.Run(() => service.Value.Sample(), stop);
                    if (!stop.IsCancellationRequested) form.Post(BridgeRouter.Event("telemetry.tick", snapshot));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    ErrorLog.Write(ex); // one bad tick must not stop the next ones
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Creates something that may fail on this PC (driver, counters, WMI): null and a log line instead of a crash.</summary>
    internal static T? Try<T>(Func<T?> create) where T : class
    {
        try { return create(); }
        catch (Exception ex) { ErrorLog.Write(ex); return null; }
    }

    private static Task<bool> Done => Task.FromResult(true);
}
