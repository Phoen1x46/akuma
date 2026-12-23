using Akuma.Core.Home;

namespace Akuma.Core.Tests;

public sealed class HealthTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 9, 20, 0, 0, TimeSpan.FromHours(3));
    static readonly HealthFacts Perfect = new(0, 55, 100 * 1024 * 1024, 4, 0, "S", Now.AddDays(-1));
    const long Gb = 1024L * 1024 * 1024;

    [Fact]
    public void Perfect_pc_is_100()
    {
        var r = Health.Rate(Perfect, Now);
        Assert.Equal(100, r.Score);
        Assert.Empty(r.Issues);
        Assert.Equal("Демон доволен", r.Verdict);
    }

    [Fact]
    public void Penalties_add_up_and_cap()
    {
        var r = Health.Rate(Perfect with { DriverProblems = 3, TweaksToApply = 12, JunkBytes = 2 * Gb, StartupEnabled = 9 }, Now);
        Assert.Equal(30, r.Issues.Single(i => i.Key == "drivers").Penalty);
        Assert.Equal(0, r.Issues.Single(i => i.Key == "tweaks").Penalty); // a suggestion, not a fault
        Assert.Equal(6, r.Issues.Single(i => i.Key == "junk").Penalty);
        Assert.Equal(5, r.Issues.Single(i => i.Key == "startup").Penalty);
        Assert.Equal(100 - 30 - 6 - 5, r.Score);
        Assert.Equal("drivers", r.Issues.Single(i => i.Key == "drivers").Tab);
        Assert.Equal("Проблемные устройства: 3", r.Issues.Single(i => i.Key == "drivers").Title);
    }

    [Fact]
    public void Score_never_below_zero()
    {
        var r = Health.Rate(new(9, 3, 40 * Gb, 30, 20, "D", Now.AddHours(-2)), Now);
        Assert.Equal(100 - 30 - 20 - 12 - 10 - 10, r.Score); // 18: all caps
        Assert.True(r.Score >= 0);
        Assert.Equal("Демону нужна помощь", r.Verdict);
    }

    [Fact]
    public void Old_session_is_ignored()
    {
        Assert.Equal(100, Health.Rate(Perfect with { LastRank = "D", LastSessionAt = Now.AddDays(-15) }, Now).Score);
        var c = Health.Rate(Perfect with { LastRank = "C", LastSessionAt = Now.AddDays(-3) }, Now);
        Assert.Equal(95, c.Score);
        Assert.Equal("games", c.Issues.Single().Tab);
    }

    [Fact]
    public void Issues_sorted_by_penalty()
    {
        var r = Health.Rate(Perfect with { SystemFreePct = 15, DriverProblems = 1, TweaksToApply = 1 }, Now);
        Assert.Equal(["drivers", "disk", "tweaks"], r.Issues.Select(i => i.Key));
        Assert.Equal(8, r.Issues[1].Penalty);
    }

    [Fact]
    public void Unknown_facts_cost_nothing()
    {
        Assert.Equal(100, Health.Rate(Perfect with { SystemFreePct = null, LastRank = null, LastSessionAt = null }, Now).Score);
        Assert.Equal(100, Health.Rate(new(null, null, null, null, null, null, null), Now).Score);
    }

    [Fact]
    public void Disk_percent_is_not_rounded_up()
    {
        var r = Health.Rate(Perfect with { SystemFreePct = 19.6 }, Now);
        Assert.Equal("На системном диске свободно 19 %", r.Issues.Single().Title);
        Assert.Equal("На системном диске свободно 9 %", Health.Rate(Perfect with { SystemFreePct = 9.7 }, Now).Issues.Single().Title);
    }

    [Theory]
    [InlineData(85, "Демон доволен")]
    [InlineData(84, "Есть над чем поработать")]
    [InlineData(60, "Есть над чем поработать")]
    [InlineData(59, "Демону нужна помощь")]
    public void Verdict_by_score(int score, string verdict) => Assert.Equal(verdict, Health.VerdictOf(score));
}

public sealed class SealsTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "akuma-seals-" + Guid.NewGuid().ToString("N"));
    string File_ => Path.Combine(_dir, "seals.json");
    DateTimeOffset _now = new(2026, 12, 9, 20, 0, 0, TimeSpan.Zero);
    static readonly SealFacts Nothing = new(0, 0, false, 5L << 30, 20, 2, false, 40);

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    SealBook Book() => new(File_, () => _now);

    [Fact]
    public void Catalog_has_eight_unique()
    {
        Assert.Equal(8, Seals.Catalog.Count);
        Assert.Equal(8, Seals.Catalog.Select(s => s.Id).Distinct().Count());
        Assert.Equal(8, Seals.Catalog.Select(s => s.Kanji).Distinct().Count());
    }

    [Fact]
    public void Nothing_earned_at_first()
    {
        var (all, fresh) = Book().Update(Nothing);
        Assert.Equal(8, all.Count);
        Assert.All(all, s => Assert.Null(s.At));
        Assert.Empty(fresh);
    }

    [Fact]
    public void Seal_once_and_kept()
    {
        var (_, first) = Book().Update(Nothing with { TweaksApplied = 1, HasRankS = true });
        Assert.Equal(["first-blade", "flawless"], first.Select(s => s.Id));
        _now = _now.AddDays(1);
        var (all, again) = Book().Update(Nothing); // conditions gone, new process
        Assert.Empty(again);
        Assert.Equal(new DateTimeOffset(2026, 12, 9, 20, 0, 0, TimeSpan.Zero), all.Single(s => s.Id == "first-blade").At);
        Assert.Null(all.Single(s => s.Id == "guardian").At);
    }

    [Fact]
    public void Every_condition_earns_its_seal()
    {
        var (_, fresh) = Book().Update(new(1, 10, true, 100L << 20, 5, 0, true, 90));
        Assert.Equal(8, fresh.Count);
    }

    [Fact]
    public void Unknown_facts_earn_nothing() // a source that could not be read must not award a seal forever
    {
        var (_, fresh) = Book().Update(new(null, null, null, null, null, null, null, null));
        Assert.Empty(fresh);
    }

    [Fact]
    public void Broken_file_is_empty_book()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(File_, "{ not json");
        var (all, fresh) = Book().Update(Nothing with { Score = 95 });
        Assert.Equal(["guardian"], fresh.Select(s => s.Id));
        Assert.Equal(8, all.Count);
    }

    [Fact]
    public void What_could_not_be_read_is_named()
    {
        Assert.Equal(["устройства", "место на диске", "мусор", "автозагрузку", "твики"], new HealthFacts(null, null, null, null, null, null, null).Unread);
        Assert.Empty(new HealthFacts(0, 50, 0, 1, 0, null, null).Unread);
    }
}
