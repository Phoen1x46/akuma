namespace Akuma.Core.Home;

/// <summary>What the health score is made of. Null = could not be read: costs nothing.</summary>
public sealed record HealthFacts(
    int? DriverProblems, double? SystemFreePct, long? JunkBytes, int? StartupEnabled, int? TweaksToApply, string? LastRank, DateTimeOffset? LastSessionAt)
{
    /// <summary>Every source was read: only then is the score trusted for a seal.</summary>
    public bool Complete => Unread.Count == 0;

    /// <summary>What Windows would not tell, for the user: «не удалось проверить» must not look like «всё в порядке».</summary>
    public IReadOnlyList<string> Unread =>
    [
        .. DriverProblems is null ? ["устройства"] : (string[])[], .. SystemFreePct is null ? ["место на диске"] : (string[])[],
        .. JunkBytes is null ? ["мусор"] : (string[])[], .. StartupEnabled is null ? ["автозагрузку"] : (string[])[],
        .. TweaksToApply is null ? ["твики"] : (string[])[],
    ];
}

/// <summary>One thing that gets in the way; Tab is where it is fixed.</summary>
public sealed record HealthIssue(string Key, string Title, string Text, int Penalty, string Tab);

public sealed record HealthReport(int Score, string Verdict, IReadOnlyList<HealthIssue> Issues);

/// <summary>PC health 0–100: start at 100, every problem takes off a fixed, capped amount — easy to explain and stable.</summary>
public static class Health
{
    const long Gb = 1024L * 1024 * 1024;

    public static string VerdictOf(int score) => score >= 85 ? "Демон доволен" : score >= 60 ? "Есть над чем поработать" : "Демону нужна помощь";

    public static HealthReport Rate(HealthFacts f, DateTimeOffset now)
    {
        var issues = new List<HealthIssue>();
        void Add(string key, string title, string text, int penalty, string tab) => issues.Add(new(key, title, text, penalty, tab));

        if (f.DriverProblems is int problems && problems > 0)
            Add("drivers", $"Проблемные устройства: {problems}", "Устройство с ошибкой или без драйвера может работать плохо или не работать вовсе.",
                Math.Min(30, 15 * problems), "drivers");
        if (f.SystemFreePct is { } free && free < 20)
            Add("disk", $"На системном диске свободно {Math.Floor(free):0} %", "Когда места мало, Windows и игры начинают подтормаживать, а обновления не ставятся.",
                free < 10 ? 20 : 8, "clean");
        if (f.JunkBytes is long junk && junk > Gb)
            Add("junk", $"Мусора: {junk / (double)Gb:0.0} ГБ".Replace('.', ','), "Временные файлы, старые обновления и кэш, которые можно удалить без вреда.",
                junk > 5 * Gb ? 12 : 6, "clean");
        if (f.StartupEnabled is int startup && startup > 7)
            Add("startup", $"В автозагрузке программ: {startup}", "Каждая из них запускается вместе с Windows и отнимает память и время загрузки.",
                startup > 12 ? 10 : 5, "clean");
        if (f.TweaksToApply is int tweaks && tweaks > 0)
            // a suggestion, not a fault: an untouched Windows is healthy, so it costs no points
            Add("tweaks", $"Можно применить игровые твики: {tweaks}", "Необязательные настройки Windows для игр — каждый можно откатить.",
                0, "tweaks");
        if (f.LastRank is "C" or "D" && f.LastSessionAt is { } at && now - at <= TimeSpan.FromDays(14))
            Add("session", $"Последняя игра — ранг {f.LastRank}", "В последней сессии было много рывков: разбор покажет, что мешало.",
                f.LastRank == "D" ? 10 : 5, "games");

        int score = Math.Clamp(100 - issues.Sum(i => i.Penalty), 0, 100);
        return new(score, VerdictOf(score), issues.OrderByDescending(i => i.Penalty).ToList());
    }
}
