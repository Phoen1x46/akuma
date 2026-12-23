using Akuma.Core.Tweaks;

namespace Akuma.Core.Tests;

public sealed class TweakEngineTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "akuma-engine-" + Guid.NewGuid().ToString("N"));
    readonly FakeSystem _sys = new();
    readonly Journal _journal;
    readonly TweakEngine _e;

    public TweakEngineTests()
    {
        _journal = new Journal(Path.Combine(_dir, "journal.json"));
        _e = new TweakEngine(_sys, _journal, () => new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));
    }

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    static Tweak T(string id) => TweakCatalog.All.Single(t => t.Id == id);

    [Fact]
    public void Apply_then_revert_restores_exact_values()
    {
        var t = T("ad-id-off");
        var a = t.Actions[0];
        _sys[a] = new(true, "1");
        _e.Apply(t);
        Assert.Equal("0", _sys[a].Value);
        Assert.Equal(TweakState.Applied, _e.Status(t).State);
        Assert.True(_e.Status(t).CanRevert);

        _e.Revert(t);
        Assert.Equal("1", _sys[a].Value);
        Assert.False(_e.Status(t).CanRevert);
        Assert.Equal(TweakState.NotApplied, _e.Status(t).State);
    }

    [Fact]
    public void Absent_value_is_deleted_on_revert()
    {
        var t = T("start-web-off");
        _e.Apply(t);
        Assert.Equal("1", _sys[t.Actions[0]].Value);
        _e.Revert(t);
        Assert.Null(_sys[t.Actions[0]].Value);
    }

    [Fact]
    public void Reapply_and_reset_keep_first_before()
    {
        var t = T("ad-id-off");
        _sys[t.Actions[0]] = new(true, "7");
        _e.Apply(t);
        _e.ResetToDefault(t);
        _e.Apply(t);
        _e.Revert(t);
        Assert.Equal("7", _sys[t.Actions[0]].Value);
    }

    [Fact]
    public void At_default_after_reset()
    {
        var t = T("ad-id-off");
        _e.Apply(t);
        Assert.False(_e.Status(t).AtDefault);
        _e.ResetToDefault(t);
        Assert.True(_e.Status(t).AtDefault);
        Assert.Equal("1", _sys[t.Actions[0]].Value);
    }

    [Fact]
    public void Failure_midway_rolls_back_and_leaves_no_entry()
    {
        var t = T("telemetry-min"); // registry, then DiagTrack, then dmwappushservice
        _sys[t.Actions[1]] = new(true, "Automatic", true);
        _sys[t.Actions[2]] = new(true, "Manual", false);
        _sys.ThrowOn = t.Actions[1].Key;

        Assert.ThrowsAny<Exception>(() => _e.Apply(t));
        Assert.Null(_sys[t.Actions[0]].Value);
        Assert.Equal("Automatic", _sys[t.Actions[1]].Value);
        Assert.Null(_journal.Get("telemetry-min"));
    }

    [Fact]
    public void Missing_service_is_skipped()
    {
        var t = T("fax-off");
        Assert.Equal(TweakState.Unavailable, _e.Status(t).State);
        _e.Apply(t);
        Assert.Empty(_sys.Writes);
    }

    [Fact]
    public void Changed_outside_akuma_is_applied_but_not_revertable()
    {
        var t = T("ad-id-off");
        _sys[t.Actions[0]] = new(true, "0");
        var s = _e.Status(t);
        Assert.Equal(TweakState.Applied, s.State);
        Assert.False(s.CanRevert);
        Assert.False(s.AtDefault);
    }

    [Fact]
    public void Partial_state()
    {
        var t = T("mouse-accel-off");
        _sys[t.Actions[0]] = new(true, "0");
        _sys[t.Actions[1]] = new(true, "6");
        _sys[t.Actions[2]] = new(true, "10");
        Assert.Equal(TweakState.Partial, _e.Status(t).State);
    }

    [Fact]
    public void Protected_action_is_refused_before_any_change()
    {
        var bad = T("fax-off") with { Id = "bad", Actions = [new ServiceAction("AmneziaVPN-service", StartMode.Disabled, StartMode.Automatic)] };
        _sys[bad.Actions[0]] = new(true, "Automatic", true);
        Assert.Throws<InvalidOperationException>(() => _e.Apply(bad));
        Assert.Throws<InvalidOperationException>(() => _e.ResetToDefault(bad with { Actions = [new ServiceAction("BFE", StartMode.Disabled, StartMode.Automatic)] }));
        Assert.Empty(_sys.Writes);
        Assert.Null(_journal.Get("bad"));
    }

    [Fact]
    public void Disabling_a_service_stops_it_and_revert_starts_it()
    {
        var t = T("spooler-off");
        _sys[t.Actions[0]] = new(true, "Automatic", true);
        _e.Apply(t);
        Assert.Equal("Disabled", _sys[t.Actions[0]].Value);
        Assert.False(_sys[t.Actions[0]].Running);
        _e.Revert(t);
        Assert.Equal("Automatic", _sys[t.Actions[0]].Value);
        Assert.True(_sys[t.Actions[0]].Running);
    }

    [Fact]
    public void Revert_without_entry_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => _e.Revert(T("ad-id-off")));
    }

    [Fact]
    public void Task_disable_and_revert()
    {
        var t = T("appraiser-off");
        _sys[t.Actions[0]] = new(true, "True");
        _sys[t.Actions[1]] = new(true, "True");
        _e.Apply(t);
        Assert.Equal("False", _sys[t.Actions[0]].Value);
        Assert.Equal(TweakState.Applied, _e.Status(t).State);
        _e.Revert(t);
        Assert.Equal("True", _sys[t.Actions[1]].Value);
    }

    [Fact]
    public void Half_done_failing_action_is_put_back()
    {
        var t = T("spooler-off");
        var a = t.Actions[0];
        _sys[a] = new(true, "Manual", true);
        _sys.ThrowAfterOn = a.Key;
        Assert.ThrowsAny<Exception>(() => _e.Apply(t));
        Assert.Equal("Manual", _sys[a].Value);
        Assert.True(_sys[a].Running);
        Assert.False(_e.Status(t).CanRevert);
    }

    [Fact]
    public void Reset_starts_an_automatic_service_again()
    {
        var t = T("spooler-off");
        var a = (ServiceAction)t.Actions[0];
        Assert.Equal(StartMode.Automatic, a.Default);
        _sys[a] = new(true, "Disabled", false);
        _e.ResetToDefault(t);
        Assert.Equal("Automatic", _sys[a].Value);
        Assert.True(_sys[a].Running);
    }

    [Fact]
    public void Unreadable_setting_shows_unavailable_instead_of_breaking_the_list()
    {
        var t = T("ad-id-off");
        _sys.ThrowOnRead = t.Actions[0].Key;
        Assert.Equal(TweakState.Unavailable, _e.Status(t).State);
        Assert.Throws<InvalidOperationException>(() => _e.Apply(t)); // and nothing is changed
        Assert.Empty(_sys.Writes);
    }

    [Fact]
    public void Second_apply_remembers_a_part_that_appeared_later()
    {
        var t = T("telemetry-min");
        _sys[t.Actions[1]] = new(true, "Automatic", true); // dmwappushservice is absent
        _e.Apply(t);
        _sys[t.Actions[2]] = new(true, "Manual", false);   // Windows brought it back
        Assert.Equal(TweakState.Partial, _e.Status(t).State);
        _e.Apply(t);
        _e.Revert(t);
        Assert.Equal("Manual", _sys[t.Actions[2]].Value);
        Assert.Equal("Automatic", _sys[t.Actions[1]].Value);
    }

    [Fact]
    public void Revert_skips_a_part_that_no_longer_exists()
    {
        var t = T("telemetry-min");
        _sys[t.Actions[1]] = new(true, "Automatic", true);
        _sys[t.Actions[2]] = new(true, "Manual", false);
        _e.Apply(t);
        _sys.State.Remove(t.Actions[2].Key); // removed by an update; sc.exe would fail on it
        _sys.ThrowOn = t.Actions[2].Key;
        _e.Revert(t);
        Assert.Equal("Automatic", _sys[t.Actions[1]].Value);
        Assert.Null(_sys[t.Actions[0]].Value);
        Assert.False(_e.Status(t).CanRevert);
    }

    [Fact]
    public void Revert_puts_back_the_rest_and_keeps_only_the_failed_part_for_the_next_try()
    {
        var t = T("telemetry-min");
        _sys[t.Actions[1]] = new(true, "Automatic", true);
        _sys[t.Actions[2]] = new(true, "Manual", false);
        _e.Apply(t);
        _sys.ThrowOn = t.Actions[2].Key;
        Assert.Throws<AggregateException>(() => _e.Revert(t));
        Assert.Equal("Automatic", _sys[t.Actions[1]].Value);
        Assert.Equal([t.Actions[2].Key], _journal.Get(t.Id)!.Before.Keys);

        _sys.ThrowOn = null;
        _e.Revert(t);
        Assert.Equal("Manual", _sys[t.Actions[2]].Value);
        Assert.False(_e.Status(t).CanRevert);
    }

    sealed class PuttingBackFails(FakeSystem inner, string key) : ISystemState
    {
        int _n;
        public ActionState Read(TweakAction a) => inner.Read(a);
        public void Write(TweakAction a, ActionState s)
        {
            if (a.Key != key) { inner.Write(a, s); return; }
            // the mode is changed, stopping times out, and the service cannot be started while it is still stopping
            if (_n++ == 0) { inner.State[a.Key] = s; throw new System.ServiceProcess.TimeoutException("stop timed out"); }
            throw new InvalidOperationException("cannot accept control messages at this time");
        }
    }

    [Fact]
    public void A_failed_undo_keeps_the_way_back()
    {
        var t = T("search-index-off");
        _sys[t.Actions[0]] = new(true, "AutomaticDelayed", true);
        var e = new TweakEngine(new PuttingBackFails(_sys, t.Actions[0].Key), _journal, () => DateTimeOffset.UnixEpoch);
        Assert.ThrowsAny<Exception>(() => e.Apply(t));
        Assert.True(e.Status(t).CanRevert);
    }

    [Fact]
    public void A_failed_second_apply_does_not_touch_the_first_way_back()
    {
        var t = T("telemetry-min");
        _sys[t.Actions[1]] = new(true, "Automatic", true);
        _e.Apply(t);
        _sys[t.Actions[2]] = new(true, "Manual", false);
        _sys.ThrowOn = t.Actions[2].Key;
        Assert.ThrowsAny<Exception>(() => _e.Apply(t));
        Assert.Equal(2, _journal.Get(t.Id)!.Before.Count);
        _sys.ThrowOn = null;
        _e.Revert(t);
        Assert.Equal("Automatic", _sys[t.Actions[1]].Value);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(11)]
    public void Untouched_memory_integrity_counts_as_default(int windows) =>
        Assert.True(_e.Status(TweakCatalog.For(windows).Single(x => x.Id == "hvci-off")).AtDefault);

    [Fact]
    public void Default_of_memory_integrity_on_windows_10_is_no_value()
    {
        var t = TweakCatalog.For(10).Single(x => x.Id == "hvci-off");
        _sys[t.Actions[0]] = new(true, "0");
        _e.ResetToDefault(t);
        Assert.Null(_sys[t.Actions[0]].Value);
    }

    [Fact]
    public void Revert_works_for_a_program_protected_since_then()
    {
        var a = new StartupApprovedAction(@"HKCU\Software\X\Run", "Some VPN", null);
        var t = new Tweak("startup:x", TweakCategory.System, Risk.Low, false, WinVer.Both, Restart.None, "x", "", "", null, [a]);
        _sys[a] = new(true, StartupApprovedAction.Disabled);
        _journal.Put(new JournalEntry(t.Id, DateTimeOffset.UnixEpoch, new Dictionary<string, ActionState> { [a.Key] = new(true, null) }));
        Assert.Throws<InvalidOperationException>(() => _e.Apply(t));
        _e.Revert(t);
        Assert.Null(_sys[a].Value);
    }
}
