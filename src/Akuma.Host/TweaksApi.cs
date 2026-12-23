using System.Text.Json;
using System.Text.Json.Serialization;
using Akuma.Core.Bridge;
using Akuma.Core.Tweaks;

namespace Akuma.Host;

/// <summary>
/// What every tab that changes the system shares: one journal, one engine, one change at a time,
/// errors to error.log and back to the UI in Russian.
/// </summary>
internal static class Changes
{
    public static readonly string Folder = DataFolder.Root;
    public static readonly Journal Journal = new(Path.Combine(Folder, "journal.json"));
    public static readonly TweakEngine Engine = new(new WindowsSystemState(), Journal, () => DateTimeOffset.Now);
    public static readonly bool Admin = Environment.IsPrivilegedProcess;
    private static readonly SemaphoreSlim Gate = new(1);
    private static int _version;

    /// <summary>Grows after every change: what was read before it (the Home health) is stale.</summary>
    public static int Version => Volatile.Read(ref _version);

    // enums as camelCase strings for the UI only; the shared bridge options stay as they are
    public static readonly JsonSerializerOptions Json = new(BridgeRouter.Json)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Runs off the UI thread, one at a time.</summary>
    public static async Task<JsonElement> Serial<T>(Func<T> work) => JsonSerializer.SerializeToElement(await Alone(work), Json);

    /// <summary>One step of a longer job that needs the PC to itself; between its steps other changes may run.</summary>
    public static async Task<T> Alone<T>(Func<T> work)
    {
        await Gate.WaitAsync();
        try { return await Task.Run(work); }
        catch (Exception ex) { ErrorLog.Write(ex); throw new InvalidOperationException(Say(ex), ex); }
        finally
        {
            Interlocked.Increment(ref _version);
            Gate.Release();
        }
    }

    /// <summary>Read-only work: off the UI thread, not waiting for changes in progress.</summary>
    public static async Task<JsonElement> Read<T>(Func<T> work)
    {
        try { return JsonSerializer.SerializeToElement(await Task.Run(work), Json); }
        catch (Exception ex) { ErrorLog.Write(ex); throw new InvalidOperationException(Say(ex), ex); }
    }

    // .NET writes access errors in English: the UI gets them in Russian
    public static string Say(Exception ex) => ex switch
    {
        // a failed change that was put back carries the first failure inside
        AggregateException { InnerExceptions.Count: > 0 } a => Say(a.InnerExceptions[0]),
        UnauthorizedAccessException or System.Security.SecurityException => "Windows не дала доступ к настройке — нужны права администратора",
        _ => ex.Message,
    };
}

/// <summary>Bridge methods of the «Оптимизация» tab. One change at a time; every change goes through the journal.</summary>
internal static class TweaksApi
{
    public sealed record IdParams(string Id);
    public sealed record ManyParams(string[] Ids, bool SkipRestorePoint);

    public sealed record TweakView(
        string Id, TweakCategory Category, Risk Risk, bool Expert, Restart Restart, string Title, string What, string Effect,
        string? Warning, bool NeedsAdmin, TweakState State, bool CanRevert, bool AtDefault, DateTimeOffset? AppliedAt);

    public sealed record TweaksList(bool Admin, int Windows, bool JournalBroken, IReadOnlyList<TweakView> Tweaks);
    public sealed record Failure(string Id, string Error);
    public sealed record ManyResult(string RestorePoint, IReadOnlyList<TweakView>? Applied, IReadOnlyList<Failure> Failed);

    public static void Register(BridgeRouter router)
    {
        var journal = Changes.Journal;
        var engine = Changes.Engine;
        bool admin = Changes.Admin;
        int windows = Environment.OSVersion.Version.Build >= 22000 ? 11 : 10;
        var catalog = TweakCatalog.Local(windows).ToDictionary(t => t.Id);

        TweakView View(Tweak t)
        {
            var s = engine.Status(t);
            return new(t.Id, t.Category, t.Risk, t.Expert, t.Restart, t.Title, t.What, t.Effect, t.Warning, t.NeedsAdmin,
                s.State, s.CanRevert, s.AtDefault, s.AppliedAt);
        }

        Tweak Find(string id) => catalog.TryGetValue(id, out var t) ? t : throw new ArgumentException($"Нет твика {id}");

        void CheckRights(Tweak t)
        {
            if (t.NeedsAdmin && !admin) throw new InvalidOperationException("Нужны права администратора");
        }

        static Task<JsonElement> Serial<T>(Func<T> work) => Changes.Serial(work);
        static string Say(Exception ex) => Changes.Say(ex);

        // only reads: must not wait for a change in progress (a driver being installed), or the page stays empty
        router.Register("tweaks.list", () => Changes.Read(() =>
            new TweaksList(admin, windows, journal.BrokenFile is not null, catalog.Values.Select(View).ToList())));

        router.Register<IdParams, JsonElement>("tweaks.apply", p => Serial(() =>
        {
            var t = Find(p.Id);
            if (t.Expert) throw new InvalidOperationException("Экспертные твики применяются с точкой восстановления");
            CheckRights(t);
            engine.Apply(t);
            return View(t);
        }));

        router.Register<IdParams, JsonElement>("tweaks.revert", p => Serial(() =>
        {
            var t = Find(p.Id);
            CheckRights(t);
            engine.Revert(t);
            return View(t);
        }));

        router.Register<IdParams, JsonElement>("tweaks.reset", p => Serial(() =>
        {
            var t = Find(p.Id);
            CheckRights(t);
            engine.ResetToDefault(t);
            return View(t);
        }));

        router.Register<ManyParams, JsonElement>("tweaks.applyMany", p => Serial(() =>
        {
            var tweaks = p.Ids.Select(Find).ToList();
            var refused = tweaks.FirstOrDefault(t => t.NeedsAdmin && !admin);
            if (refused is not null) throw new InvalidOperationException("Нужны права администратора");

            string point = "skipped";
            if (!p.SkipRestorePoint)
            {
                point = CreatePoint();
                if (point is "disabled" or "failed") return new ManyResult(point, null, []);
            }

            var applied = new List<TweakView>();
            var failed = new List<Failure>();
            foreach (var t in tweaks)
            {
                try { engine.Apply(t); applied.Add(View(t)); }
                catch (Exception ex) { ErrorLog.Write(ex); failed.Add(new(t.Id, Say(ex))); }
            }
            return new ManyResult(point, applied, failed);
        }));
    }

    internal static string CreatePoint(string description = "Akuma: перед применением твиков")
    {
        try
        {
            return RestorePoints.Create(description) switch
            {
                RestorePointResult.Created => "created",
                RestorePointResult.Recent => "recent",
                RestorePointResult.Disabled => "disabled",
                _ => "failed",
            };
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex);
            return "failed";
        }
    }
}
