using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Akuma.Core.Background;
using Akuma.Core.Bridge;
using Akuma.Core.Cleaning;
using Akuma.Core.Ritual;
using Akuma.Core.Tweaks;

namespace Akuma.Host;

/// <summary>
/// Bridge methods of the «Фон и очистка» tab. Startup and services go through the shared journal (<see cref="Changes"/>);
/// cleaning and «Завершить» cannot be undone, the UI asks first.
/// </summary>
internal static class BackgroundApi
{
    public sealed record IdParams(string Id);
    public sealed record NameParams(string Name);
    public sealed record IdsParams(string[] Ids);
    public sealed record ProgramParams(string Name, string Path);
    public sealed record OnParams(bool On);

    public sealed record ServiceItem(
        string Name, string Title, string? Description, string? Publisher, StartMode Mode, bool Running, bool Protected, bool CanRevert);
    public sealed record ProcessItem(
        string Name, string Title, string? Publisher, int Count, long MemoryBytes, double Cpu, bool Protected, bool Windows,
        string? Path, bool InRitual, string? StartupId, bool Estimated);
    public sealed record KillResult(int Killed, int Failed);
    public sealed record CleanItem(string Id, long Bytes, int Files, bool NeedsAdmin);
    public sealed record CleanTotal(long Freed, int Deleted, int Skipped);
    public sealed record RitualView(IReadOnlyList<RitualProgram> Programs, bool Power, ActiveRitual? Active, bool HighPerformance);
    public sealed record RitualStart(RitualView State, IReadOnlyList<string> Closed, IReadOnlyList<string> NotClosed);
    public sealed record RitualStop(RitualView State, IReadOnlyList<string> Started, IReadOnlyList<string> Failed);

    static readonly ConcurrentDictionary<string, string?> Publishers = new(StringComparer.OrdinalIgnoreCase);

    static string? Publisher(string? exe)
    {
        if (exe is null) return null;
        return Publishers.GetOrAdd(exe, path =>
        {
            try { return File.Exists(path) ? FileVersionInfo.GetVersionInfo(path).CompanyName?.Trim() is { Length: > 0 } c ? c : null : null; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        });
    }

    public static void Register(BridgeRouter router)
    {
        var engine = Changes.Engine;
        var journal = Changes.Journal;
        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var ritual = new Ritual(Path.Combine(Changes.Folder, "ritual.json"), new WindowsRitualSystem(), () => DateTimeOffset.Now);

        // ── startup ──
        (Dictionary<string, string> ByExe, DateTime At)? startupCache = null; // exe → startup id, for «Процессы»
        StartupItem View(StartupEntry e) =>
            StartupItems.View(e, engine.Status(StartupItems.ToTweak(e)), Publisher(CommandLine.ExePath(e.Command)));

        // giving back what Akuma itself turned off is allowed even for a program protected since then
        StartupEntry FindStartup(string id, bool giveBack = false)
        {
            var e = WindowsStartup.Read().FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("Этого элемента автозагрузки больше нет");
            if (StartupItems.IsProtected(e) && !(giveBack && journal.Get(StartupItems.ToTweak(e).Id) is not null)) throw new InvalidOperationException("Akuma не трогает защищённые программы");
            return e;
        }

        router.Register("startup.list", () => Changes.Read(() => WindowsStartup.Read().Select(View).ToList()));
        router.Register<IdParams, JsonElement>("startup.disable", p => Changes.Serial(() =>
        {
            var e = FindStartup(p.Id);
            startupCache = null;
            engine.Apply(StartupItems.ToTweak(e));
            return View(e);
        }));
        router.Register<IdParams, JsonElement>("startup.enable", p => Changes.Serial(() =>
        {
            var e = FindStartup(p.Id, giveBack: true);
            startupCache = null;
            engine.Restore(StartupItems.ToTweak(e));
            return View(e);
        }));

        // ── services ──
        var system = new WindowsSystemState();

        ServiceItem ServiceView(ServiceEntry e)
        {
            var t = ThirdPartyServices.ToTweak(e);
            var now = system.Read(t.Actions[0]);
            var mode = Enum.TryParse<StartMode>(now.Value, out var m) ? m : e.Mode;
            return new(e.Name, e.Title, e.Description, Publisher(CommandLine.ExePath(e.ImagePath)), mode, now.Running == true,
                ThirdPartyServices.IsProtected(e), engine.Status(t).CanRevert);
        }

        ServiceEntry FindService(string name, bool giveBack = false)
        {
            var e = ThirdPartyServices.Read().FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("Этой службы больше нет");
            if (ThirdPartyServices.IsProtected(e) && !(giveBack && journal.Get(ThirdPartyServices.ToTweak(e).Id) is not null)) throw new InvalidOperationException("Akuma не трогает защищённые программы");
            if (!ThirdPartyServices.IsThirdParty(e.ImagePath, windowsDir) || ThirdPartyServices.IsMicrosoft(e.Publisher)) throw new InvalidOperationException("Службы Windows меняются на вкладке «Оптимизация»");
            return e;
        }

        router.Register("services.list", () => Changes.Read(() => ThirdPartyServices.Read()
            .Where(e => ThirdPartyServices.Shown(e, journal.Get("service:" + e.Name) is not null, windowsDir))
            .Select(ServiceView).OrderBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase).ToList()));
        router.Register<NameParams, JsonElement>("services.manual", p => Changes.Serial(() =>
        {
            DriversApi.RequireIdleInstaller();
            var e = FindService(p.Name);
            engine.Apply(ThirdPartyServices.ToTweak(e));
            return ServiceView(e);
        }));
        router.Register<NameParams, JsonElement>("services.restore", p => Changes.Serial(() =>
        {
            var e = FindService(p.Name, giveBack: true);
            engine.Restore(ThirdPartyServices.ToTweak(e));
            return ServiceView(e);
        }));

        // ── processes ──
        var sampleLock = new object();
        (IReadOnlyList<ProcSample> Samples, DateTime At)? last = null;

        Dictionary<string, string> StartupByExe()
        {
            if (startupCache is { } c && (DateTime.UtcNow - c.At).TotalSeconds < 30) return c.ByExe;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // only what still starts with Windows: «Убрать из автозагрузки» is pointless for a disabled entry
            foreach (var e in WindowsStartup.Read())
                if (CommandLine.ExePath(e.Command) is { } exe && !StartupItems.IsProtected(e)
                    && engine.Status(StartupItems.ToTweak(e)).State != TweakState.Applied)
                    map.TryAdd(exe, e.Id);
            startupCache = (map, DateTime.UtcNow);
            return map;
        }

        router.Register("processes.top", () => Changes.Read(() =>
        {
            lock (sampleLock)
            {
                // the first look waits a second to measure CPU; later looks measure since the previous one
                if (last is not { } prev || (DateTime.UtcNow - prev.At).TotalSeconds > 15)
                {
                    prev = (ProcessGroups.Snapshot(), DateTime.UtcNow);
                    Thread.Sleep(1000);
                }
                var now = ProcessGroups.Snapshot();
                var at = DateTime.UtcNow;
                var top = ProcessGroups.Top(prev.Samples, now, (at - prev.At).TotalMilliseconds, Environment.ProcessorCount,
                    Environment.ProcessId, windowsDir);
                last = (now, at);
                return Items(top);
            }
        }));
        // one program by name, however little memory it takes: the list above holds only the 15 largest
        router.Register<NameParams, JsonElement>("processes.find", p => Changes.Read(() =>
            Items(ProcessGroups.Top([], ProcessGroups.Snapshot(), 0, Environment.ProcessorCount, Environment.ProcessId, windowsDir, int.MaxValue)
                .Where(g => g.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)).ToList()).FirstOrDefault()));
        List<ProcessItem> Items(IReadOnlyList<ProcessGroup> groups)
        {
            var startup = StartupByExe();
            var inRitual = ritual.State.Programs.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return groups.Select(g => new ProcessItem(g.Name, g.Title, Publisher(g.Path), g.Count, g.MemoryBytes, g.Cpu, g.Protected, g.Windows,
                g.Path, inRitual.Contains(g.Name), g.Path is not null && startup.TryGetValue(g.Path, out var id) ? id : null, g.Estimated)).ToList();
        }
        router.Register<ProgramParams, JsonElement>("processes.kill", p => Changes.Serial(() =>
        {
            DriversApi.RequireIdleInstaller();
            var (killed, failed) = ProcessGroups.Kill(p.Name, Environment.ProcessId, p.Path);
            return new KillResult(killed, failed);
        }));

        // ── cleaning ──
        IReadOnlyList<CleanTarget> Targets() => CleanCatalog.For(CleanPaths.Current());

        router.Register("clean.scan", () => Changes.Read(() =>
        {
            var now = DateTime.UtcNow;
            var list = Targets().Select(t => { var s = Cleaner.Scan(t, now); return new CleanItem(t.Id, s.Bytes, s.Files, t.NeedsAdmin); }).ToList();
            var bin = RecycleBin.Size();
            list.Add(new("recycle", bin.Bytes, bin.Files, false));
            return list;
        }));
        router.Register<IdsParams, JsonElement>("clean.run", p => Changes.Serial(() =>
        {
            DriversApi.RequireIdleInstaller();
            var chosen = Targets().Where(t => p.Ids.Contains(t.Id)).ToList();
            if (chosen.Any(t => t.NeedsAdmin) && !Changes.Admin) throw new InvalidOperationException("Нужны права администратора");
            var now = DateTime.UtcNow;
            long freed = 0;
            int deleted = 0, skipped = 0;
            foreach (var t in chosen)
            {
                var r = Cleaner.Clean(t, now);
                (freed, deleted, skipped) = (freed + r.Freed, deleted + r.Deleted, skipped + r.Skipped);
            }
            if (p.Ids.Contains("recycle"))
            {
                var r = RecycleBin.Empty();
                (freed, deleted, skipped) = (freed + r.Freed, deleted + r.Deleted, skipped + r.Skipped);
            }
            return new CleanTotal(freed, deleted, skipped);
        }));

        // ── ritual ──
        RitualView RView(RitualState s) => new(s.Programs, s.Power, s.Active, ritual.HighPerformanceAvailable);

        router.Register("ritual.get", () => Changes.Read(() => RView(ritual.State)));
        router.Register<ProgramParams, JsonElement>("ritual.add", p => Changes.Serial(() => RView(ritual.Add(new(p.Name, p.Path)))));
        router.Register<NameParams, JsonElement>("ritual.remove", p => Changes.Serial(() => RView(ritual.Remove(p.Name))));
        router.Register<OnParams, JsonElement>("ritual.setPower", p => Changes.Serial(() => RView(ritual.SetPower(p.On))));
        router.Register("ritual.start", () => Changes.Serial(() =>
        {
            DriversApi.RequireIdleInstaller();
            var r = ritual.Start();
            return new RitualStart(RView(r.State), r.Closed, r.NotClosed);
        }));
        router.Register("ritual.stop", () => Changes.Serial(() =>
        {
            var r = ritual.Stop();
            return new RitualStop(RView(r.State), r.Started, r.Failed);
        }));
    }
}
