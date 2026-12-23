using System.Text.Json;
using Akuma.Core.Bridge;
using Akuma.Core.Games;
using Akuma.Core.Nvidia;

namespace Akuma.Host;

/// <summary>
/// Bridge methods of the «NVIDIA» tab. One DRS session for the process; every call first reads the driver's settings again,
/// so a change made meanwhile in the NVIDIA app is neither shown stale nor overwritten. Changes need administrator rights.
/// </summary>
internal static class NvidiaApi
{
    public sealed record NameParams(string Name);
    public sealed record TextParams(string Text);
    public sealed record ChooseParams(string Profile, string Key, int Choice);
    public sealed record RawParams(string Profile, uint Id, uint Value);
    public sealed record IdsParams(string Profile, string? Key, uint? Id);
    public sealed record GameParams(string Game, string Exe);

    public sealed record StatusView(bool Available, string? Error, bool Admin, string? Global, string? Backup, bool JournalBroken = false);
    public sealed record GameView(string Game, string Exe, string? Profile);
    public sealed record FoundView(string Name, bool Predefined, int Settings);
    public sealed record ProfileView(
        string Name, bool IsGlobal, IReadOnlyList<string> Apps, IReadOnlyList<NvItemView> Friendly, IReadOnlyList<NvFullRow> Full, string? Backup);

    static readonly object Sync = new();
    static NvDrs? _drs;
    static NvidiaProfiles? _profiles;

    /// <summary>The session, fresh from the driver. Throws «Видеокарта NVIDIA не найдена» without NVIDIA.</summary>
    static (NvDrs Drs, NvidiaProfiles Profiles) Open()
    {
        if (_drs is { } d && _profiles is { } p)
        {
            try
            {
                d.Reload();
                return (d, p);
            }
            catch (NvApiException)
            {
                // the session went bad (a new driver was installed meanwhile): open a fresh one
                d.Dispose();
                (_drs, _profiles) = (null, null);
            }
        }
        var drs = NvDrs.Open();
        try
        {
            _profiles = new NvidiaProfiles(drs, Path.Combine(Changes.Folder, "nvidia-journal.json"), Path.Combine(Changes.Folder, "backups"),
                () => DateTime.Now);
        }
        catch
        {
            drs.Dispose();
            throw;
        }
        _drs = drs;
        return (drs, _profiles);
    }

    static T With<T>(Func<NvDrs, NvidiaProfiles, T> work)
    {
        lock (Sync)
        {
            var (drs, profiles) = Open();
            return work(drs, profiles);
        }
    }

    static T Change<T>(Func<NvDrs, NvidiaProfiles, T> work)
    {
        if (!Changes.Admin) throw new InvalidOperationException("Нужны права администратора");
        return With(work);
    }

    static ProfileView View(NvDrs drs, NvidiaProfiles p, string name)
    {
        if (drs.Find(name) is null) throw new InvalidOperationException("Профиль не найден");
        return new(name, name == drs.GlobalProfile(), drs.Apps(name), p.Friendly(name), p.Full(name), p.LastBackup);
    }

    static uint[] Ids(NvidiaProfiles p, IdsParams q) =>
        q.Key is { } key ? p.IdsOf(key) : q.Id is { } id ? [id] : throw new InvalidOperationException("Не указана настройка");

    static IReadOnlyList<(string Game, string Exe, string? Path)> Played() => new SessionStore(Path.Combine(Changes.Folder, "sessions")).Games();

    public static void Register(BridgeRouter router)
    {
        router.Register("nvidia.status", () => Changes.Read(() =>
        {
            try { return With((d, p) => new StatusView(true, null, Changes.Admin, d.GlobalProfile(), p.LastBackup, p.JournalBroken)); }
            catch (NvApiException ex) { return new StatusView(false, ex.Message, Changes.Admin, null, null); }
        }));

        router.Register("nvidia.games", () => Changes.Read(() =>
        {
            var games = Played();
            return With((_, p) => games.Select(g => new GameView(g.Game, g.Exe, p.ProfileOf(g.Exe, g.Path))).ToList());
        }));

        router.Register<TextParams, JsonElement>("nvidia.search", q => Changes.Read(() => With((d, _) =>
        {
            string text = q.Text.Trim();
            if (text.Length == 0) return new List<FoundView>();
            var found = d.Profiles().Where(x => x.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => !x.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase)).ThenBy(x => x.Name).Take(50).ToList();
            // a program's file name finds its profile too
            if (text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && d.FindByExe(text) is { } byExe && found.All(x => x.Name != byExe))
                found.Insert(0, d.Find(byExe)!);
            return found.Select(x => new FoundView(x.Name, x.Predefined, x.Settings)).ToList();
        })));

        router.Register<NameParams, JsonElement>("nvidia.profile", q => Changes.Read(() => With((d, p) => View(d, p, q.Name))));

        router.Register<ChooseParams, JsonElement>("nvidia.choose", q => Changes.Serial(() => Change((d, p) =>
        {
            p.Choose(q.Profile, q.Key, q.Choice);
            return View(d, p, q.Profile);
        })));

        router.Register<RawParams, JsonElement>("nvidia.setRaw", q => Changes.Serial(() => Change((d, p) =>
        {
            p.SetRaw(q.Profile, q.Id, q.Value);
            return View(d, p, q.Profile);
        })));

        router.Register<IdsParams, JsonElement>("nvidia.revert", q => Changes.Serial(() => Change((d, p) =>
        {
            p.Revert(q.Profile, Ids(p, q));
            return View(d, p, q.Profile);
        })));

        router.Register<IdsParams, JsonElement>("nvidia.default", q => Changes.Serial(() => Change((d, p) =>
        {
            p.Default(q.Profile, Ids(p, q));
            return View(d, p, q.Profile);
        })));

        router.Register<GameParams, JsonElement>("nvidia.createProfile", q => Changes.Serial(() =>
        {
            string exe = q.Exe.Trim();
            if (exe.Length == 0 || Path.GetFileName(exe) != exe || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Нужно имя exe-файла игры");
            string game = string.IsNullOrWhiteSpace(q.Game) ? Path.GetFileNameWithoutExtension(exe) : q.Game.Trim();
            string? path = Played().FirstOrDefault(g => g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)).Path;
            return Change((d, p) => View(d, p, p.CreateGameProfile(game, exe, path)));
        }));

        router.Register("nvidia.restoreBackup", () => Changes.Serial(() => Change((d, p) =>
        {
            p.RestoreBackup();
            return new StatusView(true, null, Changes.Admin, d.GlobalProfile(), p.LastBackup, p.JournalBroken);
        })));
    }
}
