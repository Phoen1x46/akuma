using Akuma.Core.Ritual;

namespace Akuma.Core.Tests;

public sealed class RitualTests : IDisposable
{
    const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";

    sealed class FakeRitualSystem : IRitualSystem
    {
        public List<RitualProgram> Running_ = [];
        public List<string> Schemes_ = [Balanced, Ritual.Ritual.HighPerformance];
        public string? Active = Balanced;
        public readonly List<string> Closed = [], Launched = [], SchemeCalls = [];
        public HashSet<string> WillNotClose = [];
        public HashSet<string> WillNotLaunch = [];
        public HashSet<string> HalfCloses = [];

        public IReadOnlyList<RitualProgram> Running() => [.. Running_]; // a snapshot, as Windows gives
        public bool Close(string name, string expectedPath)
        {
            if (WillNotClose.Contains(name)) return false;
            if (HalfCloses.Contains(name)) { Running_.Remove(Running_.First(p => p.Name == name)); return false; }
            Closed.Add(name);
            Running_.RemoveAll(p => p.Name == name);
            return true;
        }
        public void Launch(string path)
        {
            if (WillNotLaunch.Contains(path)) throw new InvalidOperationException("не запускается");
            Launched.Add(path);
        }
        public string? ActiveScheme() => Active;
        public IReadOnlyList<string> Schemes() => Schemes_;
        public bool SchemeFails;
        public void SetScheme(string guid)
        {
            if (SchemeFails) throw new InvalidOperationException("нет такой схемы");
            SchemeCalls.Add(guid);
            Active = guid;
        }
    }

    readonly string _dir = Path.Combine(Path.GetTempPath(), "akuma-ritual-" + Guid.NewGuid().ToString("N"));
    string File_ => Path.Combine(_dir, "ritual.json");
    readonly FakeRitualSystem _sys = new();
    static readonly RitualProgram Discord = new("Discord", @"C:\Users\u\AppData\Local\Discord\app\Discord.exe");
    static readonly RitualProgram Steam = new("steam", @"C:\Program Files (x86)\Steam\steam.exe");

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    Ritual.Ritual New() => new(File_, _sys, () => new DateTimeOffset(2026, 12, 9, 20, 0, 0, TimeSpan.Zero));

    Ritual.Ritual Ready(bool power = true)
    {
        var r = New();
        r.Add(Discord);
        r.Add(Steam);
        r.SetPower(power);
        _sys.Running_.Add(Discord);
        return r;
    }

    [Fact]
    public void SameNameDifferentFoldersSkipsBoth()
    {
        var ritual = Ready(false);
        _sys.Running_.Add(new("Discord", @"D:\Other\Discord.exe"));
        var start = ritual.Start();
        Assert.Empty(_sys.Closed);
        Assert.Equal(["Discord"], start.NotClosed);
    }

    [Fact]
    public void Start_switches_power_and_closes_running_programs_only()
    {
        var r = Ready();
        var run = r.Start();
        Assert.Equal(Ritual.Ritual.HighPerformance, _sys.Active);
        Assert.Equal(["Discord"], run.Closed);
        Assert.Empty(run.NotClosed);
        Assert.NotNull(run.State.Active);

        var undo = r.Stop();
        Assert.Equal(Balanced, _sys.Active);
        Assert.Equal([Discord.Path], _sys.Launched);
        Assert.Equal(["Discord"], undo.Started);
        Assert.Null(undo.State.Active);
    }

    [Fact]
    public void State_survives_restart_mid_ritual()
    {
        Ready().Start();
        var again = New();
        Assert.NotNull(again.State.Active);
        Assert.Equal(2, again.State.Programs.Count);
        again.Stop();
        Assert.Equal(Balanced, _sys.Active);
        Assert.Equal([Discord.Path], _sys.Launched);
    }

    [Fact]
    public void No_high_performance_keeps_scheme()
    {
        _sys.Schemes_ = [Balanced];
        var r = Ready();
        Assert.False(r.HighPerformanceAvailable);
        Assert.Null(r.Start().State.Active!.PreviousScheme);
        r.Stop();
        Assert.Empty(_sys.SchemeCalls);
    }

    [Fact]
    public void Already_high_performance_keeps_scheme()
    {
        _sys.Active = Ritual.Ritual.HighPerformance;
        var r = Ready();
        r.Start();
        r.Stop();
        Assert.Empty(_sys.SchemeCalls);
    }

    [Fact]
    public void Power_off_does_not_touch_scheme()
    {
        var r = Ready(power: false);
        r.Start();
        r.Stop();
        Assert.Empty(_sys.SchemeCalls);
    }

    [Fact]
    public void Program_that_will_not_close_is_reported()
    {
        _sys.WillNotClose.Add("Discord");
        var run = Ready().Start();
        Assert.Equal(["Discord"], run.NotClosed);
        Assert.Empty(run.Closed);
        Assert.Empty(run.State.Active!.Closed);
    }

    [Theory]
    [InlineData("AmneziaVPN", @"C:\Program Files\AmneziaVPN\AmneziaVPN.exe")]
    [InlineData("devcon", @"C:\Program Files\AmneziaVPN\devcon.exe")]
    [InlineData("explorer", @"C:\Windows\explorer.exe")]
    public void Protected_and_windows_programs_are_refused(string name, string path) =>
        Assert.Throws<InvalidOperationException>(() => New().Add(new(name, path)));

    [Fact]
    public void Protected_program_in_an_edited_file_is_never_closed()
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File_, """{"programs":[{"name":"AmneziaVPN","path":"C:\\Program Files\\AmneziaVPN\\AmneziaVPN.exe"}],"power":false,"active":null}""");
        Assert.Single(New().State.Programs); // the file is read, not set aside
        _sys.Running_.Add(new("AmneziaVPN", @"C:\Program Files\AmneziaVPN\AmneziaVPN.exe"));
        var run = New().Start();
        Assert.Empty(_sys.Closed);
        Assert.Empty(run.Closed);
    }

    [Fact]
    public void Same_program_is_not_added_twice()
    {
        var r = New();
        r.Add(Discord);
        r.Add(Discord with { Name = "discord" });
        Assert.Single(r.State.Programs);
        r.Remove("DISCORD");
        Assert.Empty(r.State.Programs);
    }

    [Fact]
    public void Second_start_is_refused()
    {
        var r = Ready();
        r.Start();
        Assert.Throws<InvalidOperationException>(r.Start);
    }

    [Fact]
    public void Stop_without_start_is_refused() => Assert.Throws<InvalidOperationException>(New().Stop);

    [Fact]
    public void Launch_failure_is_reported_and_others_start()
    {
        var r = Ready();
        _sys.Running_.Add(Steam);
        r.Start();
        _sys.WillNotLaunch.Add(Discord.Path);
        var undo = r.Stop();
        Assert.Equal(["Discord"], undo.Failed);
        Assert.Equal(["steam"], undo.Started);
        Assert.Null(undo.State.Active);
    }

    [Fact]
    public void Missing_power_plan_does_not_block_lifting()
    {
        var r = Ready();
        r.Start();
        _sys.SchemeFails = true; // the user deleted their old plan meanwhile
        var undo = r.Stop();
        Assert.Contains("план питания", undo.Failed);
        Assert.Contains("Discord", undo.Started);
        Assert.Null(undo.State.Active);
    }

    [Fact]
    public void Shared_webview_runtime_is_refused() =>
        Assert.Throws<InvalidOperationException>(() => New().Add(new("msedgewebview2",
            @"C:\Program Files (x86)\Microsoft\EdgeWebView\Application\msedgewebview2.exe")));

    [Fact]
    public void Edited_file_with_null_closed_list_still_lifts()
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File_, """{"programs":[],"power":true,"active":{"startedAt":"2026-12-09T20:00:00+00:00","previousScheme":null,"closed":null}}""");
        var undo = New().Stop();
        Assert.Null(undo.State.Active);
    }

    [Fact]
    public void Broken_file_is_set_aside()
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File_, "{ broken");
        var r = New();
        Assert.Empty(r.State.Programs);
        Assert.Single(Directory.GetFiles(_dir, "ritual.broken-*.json"));
    }

    [Fact]
    public void Parse_guids_from_powercfg()
    {
        const string output = """
            Существующие схемы управления питанием (* - активные)
            -----------------------------------
            GUID схемы питания: 381b4222-f694-41f0-9685-ff5bb260df2e  (Сбалансированная)
            GUID схемы питания: 8C5E7FDA-E8BF-4A96-9A85-A6E23A8C635C  (Высокая производительность) *
            """;
        Assert.Equal(["381b4222-f694-41f0-9685-ff5bb260df2e", "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"], WindowsRitualSystem.ParseGuids(output));
    }

    [Fact]
    public void A_program_that_lost_only_half_of_its_processes_is_started_again()
    {
        var r = Ready();
        _sys.Running_.AddRange([Discord, Discord]);
        _sys.HalfCloses.Add(Discord.Name);
        Assert.Contains(Discord.Name, r.Start().NotClosed);
        r.Stop();
        Assert.Contains(Discord.Path, _sys.Launched);
    }
}
