using System.Text.Json;
using Akuma.Core.Background;
using Akuma.Core.Bridge;
using Akuma.Core.Cleaning;
using Akuma.Core.Drivers;
using Akuma.Core.Games;
using Akuma.Core.Home;
using Akuma.Core.Tweaks;

namespace Akuma.Host;

/// <summary>«Главная»: PC health and seals. Only reads: every fix happens in its own tab, with the journal and a way back.</summary>
internal static class HomeApi
{
    public sealed record FreshParams(bool Fresh);
    public sealed record HealthView(
        int Score, string Verdict, IReadOnlyList<HealthIssue> Issues, IReadOnlyList<SealView> Seals, IReadOnlyList<SealView> NewSeals,
        DateTimeOffset CheckedAt, IReadOnlyList<string> Unread);

    static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(2);
    static readonly string SessionsFolder = Path.Combine(Changes.Folder, "sessions");
    static readonly SealBook Book = new(Path.Combine(Changes.Folder, "seals.json"), () => DateTimeOffset.Now);
    static readonly object Sync = new();
    static HealthView? _last;
    static (int Version, DateTime Sessions) _lastKey;

    static bool IsProblem(DeviceDriver d) => d.Problem != 0 && !DriverText.IsOff(d.Problem);

    /// <summary>A fact that cannot be read is null: no penalty and no seal from it.</summary>
    static T? Try<T>(Func<T?> read)
    {
        try { return read(); }
        catch (Exception ex) { ErrorLog.Write(ex); return default; }
    }

    static HealthView Check()
    {
        var engine = Changes.Engine;
        int windows = Environment.OSVersion.Version.Build >= 22000 ? 11 : 10;
        var now = DateTimeOffset.Now;

        int? drivers = Try<int?>(() => DriverInventory.Read().Count(d => IsProblem(d) && !DriverInventory.IsProtected(d)));
        double? free = Try<double?>(() =>
        {
            var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            return d.TotalSize > 0 ? 100.0 * d.AvailableFreeSpace / d.TotalSize : null;
        });
        long? junk = Try<long?>(() =>
        {
            var utc = DateTime.UtcNow;
            // without the shader cache: «Очистка» itself advises to keep it, so it must not cost points either
            return CleanCatalog.For(CleanPaths.Current()).Where(t => t.Id != "shaders").Sum(t => Cleaner.Scan(t, utc).Bytes) + RecycleBin.Size().Bytes;
        });
        int? startup = Try<int?>(() =>
        {
            var all = WindowsStartup.Read(out bool complete);
            if (!complete) return null; // a place Windows refused would make the count look better than it is
            return all.Where(e => !StartupItems.IsProtected(e))
                .Count(e => StartupItems.View(e, engine.Status(StartupItems.ToTweak(e)), null).Enabled);
        });
        var catalog = TweakCatalog.Local(windows).ToList();
        int? toApply = Try<int?>(() => catalog.Where(t => !t.Expert && t.Category == TweakCategory.Games)
            .Count(t => engine.Status(t).State is TweakState.NotApplied or TweakState.Partial));
        // applied by Akuma and still on: «Сбросить» also writes the journal, but that is not applying a tweak
        int? applied = Try<int?>(() => catalog.Count(t => Changes.Journal.Get(t.Id) is not null && engine.Status(t).State == TweakState.Applied));
        var sessions = Try(() => new SessionStore(SessionsFolder).List());
        bool? nvidia = Try<bool?>(() =>
        {
            string p = Path.Combine(Changes.Folder, "nvidia-journal.json");
            return File.Exists(p) && JsonDocument.Parse(File.ReadAllText(p)).RootElement.GetArrayLength() > 0;
        });

        var last = sessions?.FirstOrDefault();
        var facts = new HealthFacts(drivers, free, junk, startup, toApply, last?.Rank, last?.Start);
        var report = Health.Rate(facts, now);
        var recorded = sessions?.Where(s => s.Source == "akuma").ToList(); // seals are for games Akuma recorded, not imported ones

        IReadOnlyList<SealView> seals = [], fresh = [];
        try
        {
            (seals, fresh) = Book.Update(new(applied, recorded?.Count, recorded?.Any(s => s.Rank == "S"), junk, startup, drivers, nvidia,
                facts.Complete ? report.Score : null));
        }
        catch (Exception ex) { ErrorLog.Write(ex); } // the score still shows; the seals wait for the next check
        return new(report.Score, report.Verdict, report.Issues, seals, fresh, now, facts.Unread);
    }

    static DateTime SessionsChanged() => Directory.Exists(SessionsFolder) ? Directory.GetLastWriteTimeUtc(SessionsFolder) : default;

    public static void Register(BridgeRouter router)
    {
        router.Register<FreshParams?, JsonElement>("home.health", p => Changes.Read(() =>
        {
            lock (Sync)
            {
                // a change made anywhere in Akuma, or a new game session, makes the last check stale
                var key = (Changes.Version, SessionsChanged());
                if (p?.Fresh != true && _last is { } cached && key == _lastKey && DateTimeOffset.Now - cached.CheckedAt < CacheFor)
                    return cached with { NewSeals = [] };
                _lastKey = key;
                return _last = Check();
            }
        }));
    }
}
