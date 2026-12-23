using Akuma.Core.Bridge;
using Akuma.Core.Games;
using Akuma.Core.SystemInfo;
using Akuma.Core.Telemetry;

namespace Akuma.Host.Games;

/// <summary>Bridge methods and events of the «Игры» tab. The recorder itself runs from start to exit, tray included.</summary>
internal static class GamesApi
{
    public sealed record IdParams(string Id);
    /// <param name="Launches">PresentMon starts so far; Debug builds only (checks that Akuma without rights does not retry).</param>
    public sealed record GamesStatus(LiveStatus? Recording, bool AdminMissing, int? Launches);
    public sealed record StartedEvent(string Game);
    public sealed record EndedEvent(string? Id, string Game);

    private static readonly string SessionsFolder = Path.Combine(DataFolder.Root, "sessions");

    public static void Register(BridgeRouter router, MainForm form)
    {
        var store = new SessionStore(SessionsFolder);
        var recorder = new SessionRecorder(store);

        router.Register("games.list", () => Task.Run(store.List));
        router.Register<IdParams, SessionRecord?>("games.get", p => Task.Run(() => store.Get(p.Id)));
        router.Register<IdParams, bool>("games.delete", p => Task.Run(() => store.Delete(p.Id)));
        router.Register("games.status", () => Task.FromResult(Status(recorder)));

        recorder.Started += game => form.Post(BridgeRouter.Event("game.started", new StartedEvent(game)));
        recorder.Live += live => { if (form.ShownToUser) form.Post(BridgeRouter.Event("game.live", live)); };
        recorder.Ended += (game, id) => form.Post(BridgeRouter.Event("game.ended", new EndedEvent(id, game)));

        recorder.Trouble += (title, text) => { if (form.IsHandleCreated) form.BeginInvoke(() => form.Tray.Warn(title, text)); };

        form.ShutdownReason = () => recorder.Current is null ? null : "Akuma сохраняет запись игры";
        form.FormClosed += (_, _) => recorder.Stop(); // exit or Windows shutdown: the game so far is still saved
        recorder.Start();

        RegisterWidget(router, form, recorder);
    }

    private static void RegisterWidget(BridgeRouter router, MainForm form, SessionRecorder recorder)
    {
        var widget = new MiniWidget(() => recorder.Current, () =>
        {
            string gpu = HostApi.Try(() => SystemInfoReader.Read().Gpu) ?? "";
            return new TelemetryService(
                HostApi.Try<ISystemSource>(() => new SystemSource()),
                HostApi.Try(() => NvmlGpuSource.ForAdapter(gpu)),
                HostApi.Try<IGpuSource>(() => new PdhGpuSource(gpu)));
        });
        router.Register("widget.state", () => Task.FromResult(widget.On));
        router.Register("widget.toggle", () => Task.FromResult(widget.Toggle()));
        widget.Changed += on => form.Post(BridgeRouter.Event("widget.changed", on));
        form.Tray.AddToggle("Мини-виджет", () => widget.On, () => widget.Toggle());
        if (form.StartedHidden) form.HandleCreated += (_, _) => form.BeginInvoke(widget.Restore);
        else form.Shown += (_, _) => widget.Restore();
    }

    private static GamesStatus Status(SessionRecorder recorder)
    {
#if DEBUG
        int? launches = recorder.Launches;
#else
        int? launches = null;
#endif
        return new GamesStatus(recorder.Current, recorder.AdminMissing, launches);
    }
}
