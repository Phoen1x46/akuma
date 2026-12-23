using Akuma.Core.Games;

namespace Akuma.Core.Tests;

public sealed class SessionStoreTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "akuma-tests-" + Guid.NewGuid().ToString("N"));
    readonly SessionStore _store;

    public SessionStoreTests() => _store = new SessionStore(_dir);
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); }

    static SessionRecord Session(DateTimeOffset start, string exe = "dota2.exe")
    {
        var frames = Enumerable.Repeat(new Frame(10, 3, 6, true), 9000).ToList();
        var sensors = Enumerable.Range(0, 90).Select(t => new SensorSample(t, 30, 70, 60, [], 5, 8, null, null)).ToList();
        return SessionAnalyzer.Analyze("Dota 2", exe, start, frames, sensors, "RTX");
    }

    static readonly DateTimeOffset Day = new(2026, 12, 8, 18, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void Save_then_list_and_get()
    {
        var r = Session(Day);
        _store.Save(r);

        var h = Assert.Single(_store.List());
        Assert.Equal(r.Id, h.Id);
        Assert.Equal("Dota 2", h.Game);
        Assert.Equal(90, h.Seconds, 1);
        Assert.Equal(100, h.AvgFps, 1);
        Assert.Equal("S", h.Rank);
        Assert.Equal("akuma", h.Source);

        var back = _store.Get(r.Id)!;
        Assert.Equal(r.Summary, back.Summary);
        Assert.Equal(r.Fps, back.Fps);
        Assert.Equal(r.Start, back.Start);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public void List_newest_first()
    {
        _store.Save(Session(Day));
        _store.Save(Session(Day.AddHours(2), "cs2.exe"));
        Assert.Equal(["cs2", "dota2"], _store.List().Select(h => h.Id.Split('-')[2]));
    }

    [Fact]
    public void A_real_length_match_is_listed_not_only_readable()
    {
        // files over 16 KB used to vanish from the list (they were read in parts), although Get could open them
        var rnd = new Random(1);
        var frames = Enumerable.Range(0, 70_000).Select(_ => new Frame(8 + rnd.NextDouble() * 4, 3, 6, true)).ToList();
        var sensors = Enumerable.Range(0, 700).Select(t => new SensorSample(t, 30 * rnd.NextDouble(), 99 * rnd.NextDouble(), 60 + rnd.NextDouble(), [], 5, 8, null, null)).ToList();
        var r = SessionAnalyzer.Analyze("Dota 2", "dota2.exe", Day, frames, sensors, "RTX");
        _store.Save(r);
        Assert.True(new FileInfo(Path.Combine(_dir, r.Id + ".json")).Length > 20_000);
        Assert.Equal(r.Id, Assert.Single(_store.List()).Id);
        Assert.Single(_store.Games());
    }

    [Fact]
    public void Games_are_distinct_latest_first()
    {
        _store.Save(Session(Day));
        _store.Save(Session(Day.AddHours(2), "cs2.exe"));
        _store.Save(Session(Day.AddHours(3), "DOTA2.exe"));
        _store.Save(Session(Day.AddHours(1), "")); // legacy record without exe
        Assert.Equal([("Dota 2", "DOTA2.exe", null), ("Counter-Strike 2", "cs2.exe", null)], _store.Games());
    }

    [Fact]
    public void Missing_fps_is_not_listed_as_a_readable_record()
    {
        var r = Session(Day);
        _store.Save(r);
        string file = Path.Combine(_dir, r.Id + ".json");
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        Assert.True(json.Remove("fps"));
        File.WriteAllText(file, json.ToJsonString());
        Assert.Null(_store.Get(r.Id));
        Assert.Empty(_store.List());
        Assert.Empty(_store.Games());
    }

    [Fact]
    public void List_skips_broken_file()
    {
        _store.Save(Session(Day));
        File.WriteAllText(Path.Combine(_dir, "bad.json"), "{oops");
        File.WriteAllText(Path.Combine(_dir, "empty.json"), "{}");
        Assert.Single(_store.List());
        Assert.Null(_store.Get("bad"));
        Assert.Null(_store.Get("empty"));
    }

    [Fact]
    public void Delete_rejects_path_tricks()
    {
        var r = Session(Day);
        _store.Save(r);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(_dir)!, "akuma-outside.json"), "keep");
        try
        {
            Assert.False(_store.Delete("..\\akuma-outside"));
            Assert.False(_store.Delete("../akuma-outside"));
            Assert.False(_store.Delete(""));
            Assert.False(_store.Delete("Upper-Case"));
            Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(_dir)!, "akuma-outside.json")));
            Assert.Null(_store.Get("..\\akuma-outside"));

            Assert.True(_store.Delete(r.Id));
            Assert.Null(_store.Get(r.Id));
            Assert.False(_store.Delete(r.Id));
        }
        finally { File.Delete(Path.Combine(Path.GetDirectoryName(_dir)!, "akuma-outside.json")); }
    }

    [Fact]
    public void LegacyGameNameIsNormalized()
    {
        var r = Session(Day, "dota2.exe") with { Game = "dota 2 beta" };
        _store.Save(r);
        Assert.Equal("Dota 2", _store.Get(r.Id)!.Game);
        Assert.Equal("Dota 2", Assert.Single(_store.List()).Game);
    }
}
