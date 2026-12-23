using Akuma.Core.Games;

namespace Akuma.Core.Tests;

public sealed class RecorderFlowTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "akuma-rec-" + Guid.NewGuid().ToString("N"));
    readonly SessionStore _store;
    DateTimeOffset _clock = new(2026, 12, 8, 21, 0, 0, TimeSpan.FromHours(1));

    public RecorderFlowTests() => _store = new SessionStore(_dir);
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    /// <summary>Emits frames like PresentMon would and moves the fake clock by each frame's time.</summary>
    sealed class FakeFeed(RecorderFlowTests t, FeedResult result, params (string Chain, int Count, double Ms)[] runs) : IFrameFeed
    {
        public int Calls;

        public Task<FeedResult> RunAsync(int pid, Action<string, Frame> onFrame, CancellationToken ct)
        {
            Calls++;
            foreach (var (chain, count, ms) in runs)
                for (int i = 0; i < count; i++)
                {
                    t._clock = t._clock.AddMilliseconds(ms);
                    onFrame(chain, new Frame(ms, ms * 0.3, ms * 0.6, true));
                }
            return Task.FromResult(result);
        }
    }

    SensorSample Sensor(double t) => new(t, 30, 70, 60, [], 5, 8, null, null);

    RecorderFlow Flow(IFrameFeed feed) => new(feed, Sensor, _store, () => _clock, "RTX");

    [Fact]
    public async Task Saves_session_after_60_seconds()
    {
        var flow = Flow(new FakeFeed(this, FeedResult.Ended, ("0x1", 7000, 10)));
        var r = await flow.RecordAsync(1234, "Dota 2", "dota2.exe", CancellationToken.None);

        Assert.NotNull(r);
        Assert.Equal(70, r!.Summary.Seconds, 0);
        Assert.Equal(100, r.Summary.AvgFps, 1);
        Assert.InRange(r.Gpu.Count(g => g is not null), 68, 70);
        var h = Assert.Single(_store.List());
        Assert.Equal("Dota 2", h.Game);
    }

    [Fact]
    public async Task Short_session_not_saved()
    {
        var r = await Flow(new FakeFeed(this, FeedResult.Ended, ("0x1", 3000, 10))).RecordAsync(1, "G", "g.exe", CancellationToken.None);
        Assert.Null(r);
        Assert.Empty(_store.List());
    }

    [Fact]
    public async Task Needs_admin_sets_flag_and_stops_trying()
    {
        var feed = new FakeFeed(this, FeedResult.NeedsAdmin);
        var flow = Flow(feed);
        Assert.Null(await flow.RecordAsync(1, "G", "g.exe", CancellationToken.None));
        Assert.True(flow.AdminMissing);
        Assert.Null(await flow.RecordAsync(1, "G", "g.exe", CancellationToken.None));
        Assert.Equal(1, feed.Calls);
        Assert.Empty(_store.List());
    }

    [Fact]
    public async Task Two_runs_make_two_sessions()
    {
        var flow = Flow(new FakeFeed(this, FeedResult.Ended, ("0x1", 6500, 10)));
        await flow.RecordAsync(1, "Dota 2", "dota2.exe", CancellationToken.None);
        _clock = _clock.AddMinutes(5);
        await flow.RecordAsync(2, "Dota 2", "dota2.exe", CancellationToken.None);
        Assert.Equal(2, _store.List().Count);
    }

    [Fact]
    public async Task Live_status_every_second()
    {
        var flow = Flow(new FakeFeed(this, FeedResult.Ended, ("0x1", 6500, 10)));
        var live = new List<LiveStatus>();
        flow.Live += live.Add;
        await flow.RecordAsync(1, "Dota 2", "dota2.exe", CancellationToken.None);
        Assert.InRange(live.Count, 63, 65);
        Assert.Equal("Dota 2", live[^1].Game);
        Assert.Equal(100, live[^1].Fps, 0);
        Assert.InRange(live[^1].Seconds, 63, 65);
    }

    [Fact]
    public async Task Main_chain_decides_the_numbers()
    {
        // an overlay presenting 20 times slower must not drag the game's FPS down
        var feed = new FakeFeed(this, FeedResult.Ended, ("0xGAME", 3500, 10), ("0xOVERLAY", 50, 200), ("0xGAME", 3500, 10));
        var r = await Flow(feed).RecordAsync(1, "G", "g.exe", CancellationToken.None);
        Assert.Equal(100, r!.Summary.AvgFps, 1);
    }

    [Fact]
    public async Task Failed_feed_saves_what_was_recorded()
    {
        var r = await Flow(new FakeFeed(this, FeedResult.Failed, ("0x1", 6500, 10))).RecordAsync(1, "G", "g.exe", CancellationToken.None);
        Assert.NotNull(r);
        Assert.Single(_store.List());
    }

    [Fact]
    public async Task Time_out_of_focus_is_a_pause_not_a_dip()
    {
        // a borderless game keeps drawing ~10 FPS behind a browser: that minute is a pause, not a dip
        var t0 = _clock;
        var feed = new FakeFeed(this, FeedResult.Ended, ("0x1", 3000, 10), ("0x1", 600, 100), ("0x1", 3500, 10));
        var flow = new RecorderFlow(feed, Sensor, _store, () => _clock, "RTX",
            inFront: () => _clock - t0 < TimeSpan.FromSeconds(30) || _clock - t0 > TimeSpan.FromSeconds(90.05));
        var r = await flow.RecordAsync(1, "G", "g.exe", CancellationToken.None);

        Assert.Equal(100, r!.Summary.AvgFps, 0);
        Assert.InRange(r.Summary.Seconds, 64, 66);
        Assert.Equal(0, r.Summary.Stutters);
        Assert.Empty(r.Dips);
        Assert.InRange((r.End - r.Start).TotalSeconds, 124, 126);
    }

    [Fact]
    public async Task Recreated_swapchain_continues_the_session()
    {
        // changing resolution or display mode makes a new swapchain: both halves are one session
        var r = await Flow(new FakeFeed(this, FeedResult.Ended, ("0xA", 4000, 10), ("0xB", 4000, 10)))
            .RecordAsync(1, "G", "g.exe", CancellationToken.None);
        Assert.NotNull(r);
        Assert.InRange(r!.Summary.Seconds, 79, 81);
        Assert.InRange(r.Fps.Count, 79, 81);
    }

    [Fact]
    public async Task Sensors_line_up_with_the_main_chain()
    {
        // a launcher presents for 5 s while the game starts: the session starts with the game's chain
        var t0 = _clock;
        var feed = new FakeFeed(this, FeedResult.Ended, ("0xL", 500, 10), ("0xG", 1, 10), ("0xL", 10, 10), ("0xG", 7000, 10));
        var r = await Flow(feed).RecordAsync(1, "G", "g.exe", CancellationToken.None);
        Assert.InRange((r!.Start - t0).TotalSeconds, 5, 5.1);
        Assert.InRange(r.Gpu.Count(g => g is not null), r.Fps.Count - 2, r.Fps.Count);
    }

    [Fact]
    public async Task A_reused_swapchain_address_keeps_the_whole_match()
    {
        // full screen → window → full screen → window: Windows gives the closed chain's address to the new one
        var r = await Flow(new FakeFeed(this, FeedResult.Ended, ("0xA", 4000, 10), ("0xB", 4000, 10), ("0xA", 4000, 10), ("0xB", 4000, 10)))
            .RecordAsync(1, "G", "g.exe", CancellationToken.None);
        Assert.InRange(r!.Summary.Seconds, 158, 161);
    }

    [Fact]
    public async Task A_clock_set_back_during_a_match_changes_nothing()
    {
        var t0 = _clock;
        var flow = new RecorderFlow(new FakeFeed(this, FeedResult.Ended, ("0x1", 9000, 10)), Sensor, _store,
            () => _clock - t0 > TimeSpan.FromSeconds(30) ? _clock.AddHours(-1) : _clock, "RTX", elapsed: () => _clock - t0);
        var live = 0;
        flow.Live += _ => live++;
        var r = await flow.RecordAsync(1, "G", "g.exe", CancellationToken.None);
        Assert.InRange(live, 88, 90);
        Assert.InRange(r!.Gpu.Count(g => g is not null), 88, 90);
        Assert.Equal(90, r.Summary.Seconds, 0);
    }

    [Fact]
    public async Task A_match_the_disk_refused_is_saved_later()
    {
        File.WriteAllText(_dir, "a file where the folder must be");
        var flow = Flow(new FakeFeed(this, FeedResult.Ended, ("0x1", 7000, 10)));
        Assert.Null(await flow.RecordAsync(1, "Dota 2", "dota2.exe", CancellationToken.None));
        Assert.Equal(1, flow.Unsaved);
        Assert.Empty(flow.SaveAgain());
        File.Delete(_dir);
        Assert.Equal("Dota 2", Assert.Single(flow.SaveAgain()).Game);
        Assert.Equal(0, flow.Unsaved);
        Assert.Single(_store.List());
    }

    [Fact]
    public async Task A_blink_of_the_focus_does_not_stretch_the_match()
    {
        // every 10 s a notification takes the focus for 0.2 s
        var t0 = _clock;
        var flow = new RecorderFlow(new FakeFeed(this, FeedResult.Ended, ("0x1", 12_000, 10)), Sensor, _store, () => _clock, "RTX",
            inFront: () => (_clock - t0).TotalSeconds % 10 > 0.2);
        var r = await flow.RecordAsync(1, "G", "g.exe", CancellationToken.None);
        Assert.InRange(r!.Summary.Seconds, 119, 121);
        Assert.InRange((r.End - r.Start).TotalSeconds, 119, 121);
    }

    [Fact]
    public async Task Live_numbers_follow_the_chain_on_screen()
    {
        // after a change of resolution the old chain is longer, but the game now draws 60 FPS into the new one
        var flow = Flow(new FakeFeed(this, FeedResult.Ended, ("0xA", 20_000, 5), ("0xB", 600, 1000.0 / 60)));
        var live = new List<LiveStatus>();
        flow.Live += live.Add;
        await flow.RecordAsync(1, "G", "g.exe", CancellationToken.None);
        Assert.InRange(live[^1].Fps, 59, 61);
    }

    [Fact]
    public async Task Live_low_ignores_the_pause()
    {
        // a minute behind other windows, then the game again
        var t0 = _clock;
        var flow = new RecorderFlow(new FakeFeed(this, FeedResult.Ended, ("0x1", 6000, 10), ("0x1", 600, 100), ("0x1", 1000, 10)), Sensor, _store,
            () => _clock, "RTX", inFront: () => (_clock - t0).TotalSeconds is < 60 or > 120.05);
        var live = new List<LiveStatus>();
        flow.Live += live.Add;
        await flow.RecordAsync(1, "G", "g.exe", CancellationToken.None);
        Assert.InRange(live[^1].Low1Fps, 95, 105);
    }

    [Fact]
    public async Task The_path_of_the_game_is_kept_with_the_match()
    {
        await Flow(new FakeFeed(this, FeedResult.Ended, ("0x1", 7000, 10))).RecordAsync(1, "NFS", "nfs.exe", CancellationToken.None, @"D:\Games\NFS\nfs.exe");
        Assert.Equal(("NFS", "nfs.exe", @"D:\Games\NFS\nfs.exe"), Assert.Single(_store.Games()));
    }
}
