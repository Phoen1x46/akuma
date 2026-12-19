using System.Text.Json;

namespace Akuma.Core.Home;

/// <summary>Null = could not be read: a seal is never earned on an unknown.</summary>
public sealed record SealFacts(
    int? TweaksApplied, int? Sessions, bool? HasRankS, long? JunkBytes, int? StartupEnabled, int? DriverProblems, bool? NvidiaChanged, int? Score);

/// <summary>A hanko seal; At is when it was earned, null while it is not.</summary>
public sealed record SealView(string Id, string Kanji, string Title, string Text, DateTimeOffset? At);

public static class Seals
{
    public sealed record Seal(string Id, string Kanji, string Title, string Text, Func<SealFacts, bool> Earned);

    public static readonly IReadOnlyList<Seal> Catalog =
    [
        new("first-blade", "刃", "Первый клинок", "Применить первый твик", f => f.TweaksApplied > 0),
        new("ten-battles", "十", "Десять битв", "Записать 10 игровых сессий", f => f.Sessions >= 10),
        new("flawless", "極", "Безупречный бой", "Сыграть сессию с рангом S", f => f.HasRankS == true),
        new("clean-house", "浄", "Чистый дом", "Оставить меньше 300 МБ мусора", f => f.JunkBytes < 300L * 1024 * 1024),
        new("light-start", "速", "Лёгкий старт", "Оставить в автозагрузке 5 программ или меньше", f => f.StartupEnabled <= 5),
        new("strong-soul", "魂", "Крепкая душа", "Ни одного проблемного устройства", f => f.DriverProblems == 0),
        new("green-demon", "緑", "Зелёный демон", "Изменить настройку NVIDIA", f => f.NvidiaChanged == true),
        new("guardian", "守", "Страж", "Довести здоровье ПК до 90", f => f.Score >= 90),
    ];
}

/// <summary>Seals earned so far, in seals.json. A seal once earned stays, even when its condition is gone.</summary>
public sealed class SealBook(string path, Func<DateTimeOffset> now)
{
    readonly object _gate = new();

    public (IReadOnlyList<SealView> All, IReadOnlyList<SealView> New) Update(SealFacts f)
    {
        lock (_gate)
        {
            var earned = Load();
            var fresh = Seals.Catalog.Where(s => !earned.ContainsKey(s.Id) && s.Earned(f)).ToList();
            if (fresh.Count > 0)
            {
                foreach (var s in fresh) earned[s.Id] = now();
                Save(earned);
            }
            SealView View(Seals.Seal s) => new(s.Id, s.Kanji, s.Title, s.Text, earned.TryGetValue(s.Id, out var at) ? at : null);
            return (Seals.Catalog.Select(View).ToList(), fresh.Select(View).ToList());
        }
    }

    Dictionary<string, DateTimeOffset> Load()
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, DateTimeOffset>>(File.ReadAllText(path)) ?? [] : []; }
        catch (JsonException) { return []; }
    }

    void Save(Dictionary<string, DateTimeOffset> earned)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(earned));
        File.Move(tmp, path, true);
    }
}
