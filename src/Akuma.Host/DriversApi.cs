using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Akuma.Core.Bridge;
using Akuma.Core.Drivers;
using Akuma.Core.SystemInfo;

namespace Akuma.Host;

/// <summary>
/// Bridge methods of the «Драйверы» tab. Looking is free (lists, checks); installing is the user's button only,
/// after a restore point, and needs administrator rights.
/// </summary>
internal static class DriversApi
{
    public sealed record IdParams(string Id);
    public sealed record InstallParams(string[] Ids, bool SkipRestorePoint);
    public sealed record SkipParams(bool SkipRestorePoint);

    public sealed record DeviceView(
        string Id, string Name, string Class, string ClassTitle, string? Provider, string? Version, DateTime? Date, string Age,
        string? Problem, bool Off, bool Important, bool Protected);
    public sealed record GpuView(string Name, string? Version, string Vendor);
    public sealed record ListView(IReadOnlyList<DeviceView> Devices, GpuView? Gpu, bool Admin, bool DriversRestricted, bool BackgroundLimited);
    public sealed record UpdateView(
        string Id, string Title, string ClassTitle, string? Manufacturer, DateTime? Date, long Bytes, string? DeviceName, bool Protected);
    public sealed record LatestView(string Version, DateTime? Date, string? Size, string Url);
    public sealed record NvidiaView(LatestView? Latest, bool Newer, string? Error);
    public sealed record CheckView(IReadOnlyList<UpdateView>? WindowsUpdate, string? WindowsUpdateError, NvidiaView? Nvidia, DateTimeOffset CheckedAt);
    public sealed record InstallView(string RestorePoint, int Installed, int Failed, bool Reboot);
    public sealed record NvidiaInstallView(string RestorePoint, bool Started);
    public sealed record ProgressEvent(string Source, string Stage, int Percent);
    /// <param name="Note">how the last install ended, for a page that was not there to hear it (the window was in the tray)</param>
    /// <param name="At">when it ended: the page shows each note once</param>
    public sealed record StateView(bool Busy, ProgressEvent? Progress, bool Launched, bool Reboot, string? Note, bool Failed, long At);

    /// <summary>Progress reported right away, in order (Progress&lt;T&gt; posts to the thread pool and can reorder).</summary>
    sealed class Now(Action<int> report) : IProgress<int> { public void Report(int value) => report(value); }
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(60) };

    static GpuView? Gpu(IReadOnlyList<DeviceDriver> devices)
    {
        var g = DisplayAdapter.Select(devices, SystemInfoReader.Read().Gpu);
        if (g is null) return null;
        var vendor = DisplayAdapter.Vendor(g);
        return new(g.Name, vendor == "nvidia" ? DriverVersion.NvidiaVersion(g.Version) ?? g.Version : g.Version, vendor);
    }

    // All accesses are serialized through Changes.Serial. Keep the launcher's process handle
    // so that cleanup queued during the download cannot interrupt its installation.
    static Process? _installer;
    static bool InstallerRuns()
    {
        try { return _installer is { HasExited: false }; }
        catch (InvalidOperationException) { return false; } // just disposed by a change that found it finished
    }
    internal static void RequireIdleInstaller()
    {
        if (_installer is null) return;
        if (!_installer.HasExited)
            throw new InvalidOperationException("Дождись завершения установщика NVIDIA и повтори действие.");
        _installer.Dispose();
        _installer = null;
    }

    public static void Register(BridgeRouter router, MainForm form)
    {
        // what an install is doing is kept here: the page that asked for it may be gone when it ends
        var state = new StateView(false, null, false, false, null, false, 0);
        StateView State() => state with { Launched = InstallerRuns() };
        void Progress(string source, string stage, int percent)
        {
            var now = new ProgressEvent(source, stage, percent);
            state = state with { Progress = now };
            form.Post(BridgeRouter.Event("drivers.progress", now));
        }
        async Task<JsonElement> Tracked(Func<Action<string, bool>, Task<JsonElement>> work)
        {
            state = state with { Busy = true, Progress = null, Note = null };
            (string Note, bool Failed) end = ("Установка не закончилась", true);
            try { return await work((note, failed) => end = (note, failed)); }
            catch (Exception ex) { end = (Changes.Say(ex), true); throw; }
            finally
            {
                state = state with { Busy = false, Progress = null, Note = end.Note, Failed = end.Failed, At = DateTimeOffset.Now.ToUnixTimeMilliseconds() };
                form.Post(BridgeRouter.Event("drivers.state", State()));
            }
        }
        const string NoPoint = "Не удалось создать точку восстановления. Открой «Драйверы» и нажми «Установить» ещё раз.";
        router.Register("drivers.state", () => Task.FromResult(State()));
        CancellationTokenSource? downloading = null;

        DeviceView View(DeviceDriver d) => new(d.Id, d.Name, d.Class, DriverText.ClassTitle(d.Class), d.Provider, d.Version, d.Date,
            DriverText.Age(d.Date, DateTime.Now), DriverText.Problem(d.Problem), DriverText.IsOff(d.Problem),
            DriverInventory.Important(d), DriverInventory.IsProtected(d));

        router.Register("drivers.list", () => Changes.Read(() =>
        {
            var all = DriverInventory.Read();
            static int? Policy(string section, string name)
            {
                try
                {
                    using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\" + section);
                    return key?.GetValue(name) as int?;
                }
                catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { return null; }
            }
            return new ListView(all.OrderBy(d => DriverText.ClassTitle(d.Class)).ThenBy(d => d.Name).Select(View).ToList(), Gpu(all), Changes.Admin,
                Policy("WindowsUpdate", "ExcludeWUDriversInQualityUpdate") == 1,
                Policy("DeliveryOptimization", "DOPercentageMaxBackgroundBandwidth") is > 0 and < 100);
        }));

        // ── check: Windows Update and NVIDIA side by side; a second click while checking waits for the same check ──
        var checkLock = new object();
        Task<CheckView>? checking = null;

        async Task<CheckView> Check()
        {
            var devices = await Task.Run(DriverInventory.Read);
            var wu = Task.Run(() => WindowsUpdateDrivers.Match(devices, WindowsUpdateDrivers.Search()));
            NvidiaView? nvidia = null;
            if (Gpu(devices) is { Vendor: "nvidia" } gpu)
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    var r = await NvidiaDrivers.CheckAsync(gpu.Name, Environment.OSVersion.Version.Build, Http, Changes.Folder, cts.Token);
                    nvidia = new(r.Latest is { } l ? new LatestView(l.Version, l.Date, l.Size, l.Url) : null,
                        r.Latest is { } x && gpu.Version is { } v && DriverVersion.Compare(x.Version, v) > 0, r.Error);
                }
                catch (Exception ex) // one source failing never costs the other source its answer
                {
                    ErrorLog.Write(ex);
                    nvidia = new(null, false, "Сервер NVIDIA ответил непонятно");
                }
            }
            IReadOnlyList<UpdateView>? updates = null;
            string? error = null;
            try
            {
                updates = (await wu).Select(u =>
                {
                    var device = devices.FirstOrDefault(d => d.Id == u.DeviceId);
                    return new UpdateView(u.Id, u.Title, DriverText.ClassTitle(device?.Class ?? u.Class ?? ""), u.Manufacturer, u.Date, u.Bytes,
                        device?.Name, WindowsUpdateDrivers.IsProtected(u, devices));
                }).ToList();
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex);
                error = ex is UnauthorizedAccessException ? "Нужны права администратора" : WindowsUpdateDrivers.Say(ex);
            }
            return new(updates, error, nvidia, DateTimeOffset.Now);
        }

        router.Register("drivers.check", () =>
        {
            Task<CheckView> task;
            lock (checkLock)
            {
                if (checking is null || checking.IsCompleted) checking = Check();
                task = checking;
            }
            return Changes.Read(() => task.GetAwaiter().GetResult());
        });

        // ── install ──
        router.Register<InstallParams, JsonElement>("drivers.install", p => Tracked(end => Changes.Serial(() =>
        {
            if (!Changes.Admin) throw new InvalidOperationException("Нужны права администратора");
            string point = "skipped";
            if (!p.SkipRestorePoint)
            {
                Progress("wu", "restore", 0);
                point = TweaksApi.CreatePoint("Akuma: перед установкой драйвера");
                if (point is "disabled" or "failed") { end(NoPoint, true); return new InstallView(point, 0, 0, false); }
            }
            try
            {
                var r = WindowsUpdateDrivers.Install(p.Ids, DriverInventory.Read(), (stage, x) => Progress("wu", stage, x));
                state = state with { Reboot = state.Reboot || r.Reboot };
                end($"Установлено драйверов: {r.Installed}" + (r.Failed > 0 ? $", не установилось: {r.Failed}. Подробности — в журнале Windows Update" : ""), r.Failed > 0);
                return new InstallView(point, r.Installed, r.Failed, r.Reboot);
            }
            catch (COMException ex) { throw new InvalidOperationException(WindowsUpdateDrivers.Say(ex), ex); }
        })));

        // the download may take an hour: only what comes before and after it holds up other changes
        int nvidiaBusy = 0;
        router.Register<SkipParams, JsonElement>("drivers.nvidiaInstall", async p =>
        {
            if (Interlocked.Exchange(ref nvidiaBusy, 1) == 1) throw new InvalidOperationException("Драйвер NVIDIA уже скачивается");
            try
            {
                return await Tracked(async end =>
                {
                    var (point, latest) = await Changes.Alone(() => PrepareNvidia(p));
                    if (latest is null)
                    {
                        end(NoPoint, true);
                        return JsonSerializer.SerializeToElement(new NvidiaInstallView(point, false), Changes.Json);
                    }
                    string path;
                    try { path = await Task.Run(() => DownloadNvidia(latest)); }
                    catch (Exception ex) { ErrorLog.Write(ex); throw new InvalidOperationException(Changes.Say(ex), ex); }
                    var started = await Changes.Serial(() => { StartNvidia(path); return new NvidiaInstallView(point, true); });
                    end("Установщик NVIDIA запущен — дальше шаги в его окне", false);
                    return started;
                });
            }
            finally { Volatile.Write(ref nvidiaBusy, 0); }
        });

        (string Point, NvidiaDriver? Latest) PrepareNvidia(SkipParams p)
        {
            RequireIdleInstaller();
            if (!Changes.Admin) throw new InvalidOperationException("Нужны права администратора");
            var devices = DriverInventory.Read();
            if (Gpu(devices) is not { Vendor: "nvidia" } gpu) throw new InvalidOperationException("Видеокарта NVIDIA не найдена");
            using var look = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var check = NvidiaDrivers.CheckAsync(gpu.Name, Environment.OSVersion.Version.Build, Http, Changes.Folder, look.Token).GetAwaiter().GetResult();
            var latest = check.Latest ?? throw new InvalidOperationException(check.Error ?? "Сервер NVIDIA не ответил");

            string point = "skipped";
            if (!p.SkipRestorePoint)
            {
                Progress("nvidia", "restore", 0);
                point = TweaksApi.CreatePoint("Akuma: перед установкой драйвера NVIDIA");
                if (point is "disabled" or "failed") return (point, null);
            }
            return (point, latest);
        }

        string DownloadNvidia(NvidiaDriver latest)
        {
            // %ProgramData%\Akuma\downloads: only administrators can write there, so nobody swaps the file Akuma runs
            DownloadFolder.Prepare(DownloadFolder.Default);
            using var cancel = new CancellationTokenSource(TimeSpan.FromHours(2));
            downloading = cancel;
            try
            {
                return NvidiaDrivers.DownloadAsync(latest, DownloadFolder.Default, Http, new Now(x => Progress("nvidia", "download", x)), cancel.Token)
                    .GetAwaiter().GetResult();
            }
            finally { downloading = null; }
        }

        void StartNvidia(string path)
        {
            RequireIdleInstaller();
            // held open (others may only read) from the signature check until Windows has started it: it cannot be swapped in between
            using (var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Progress("nvidia", "verify", 100);
                if (Signature.Signer(path, checkRevocation: true) != "NVIDIA Corporation")
                {
                    // signed by NVIDIA, but Windows could not ask whether the certificate was revoked (no internet, proxy)
                    var offline = Signature.Signer(path) == "NVIDIA Corporation";
                    held.Dispose();
                    File.Delete(path);
                    throw new InvalidOperationException(offline
                        ? "Не удалось проверить, не отозвана ли подпись NVIDIA (нет связи с сервером проверки) — установка отменена"
                        : "Файл не подписан NVIDIA или подпись отозвана — установка отменена");
                }
                // the installer's own window: the user goes through NVIDIA's steps
                _installer = Process.Start(new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)! })
                    ?? throw new InvalidOperationException("Не удалось запустить установщик NVIDIA.");
            }
        }

        // not behind the gate: it has to reach a download that holds the gate
        router.Register("drivers.cancel", () =>
        {
            downloading?.Cancel();
            return Task.FromResult(JsonSerializer.SerializeToElement<object?>(null));
        });

        // ── Windows' own device window: its «Откатить» is active exactly when Windows kept the previous driver ──
        router.Register<IdParams, JsonElement>("drivers.properties", p => Changes.Read(() =>
        {
            var d = DriverInventory.Read().FirstOrDefault(x => x.Id.Equals(p.Id, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("Этого устройства больше нет");
            if (DriverInventory.IsProtected(d)) throw new InvalidOperationException("Akuma не трогает защищённые программы");
            using var _ = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "rundll32.exe"))
            {
                ArgumentList = { "devmgr.dll,DeviceProperties_RunDLL", "/DeviceID", d.Id },
                UseShellExecute = false,
            });
            return (object?)null;
        }));
    }
}
