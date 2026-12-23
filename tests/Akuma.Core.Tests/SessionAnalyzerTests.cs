using Akuma.Core.Games;

namespace Akuma.Core.Tests;

public class SessionAnalyzerTests
{
    static readonly DateTimeOffset Start = new(2026, 12, 8, 18, 36, 34, TimeSpan.FromHours(1));

    static IEnumerable<Frame> Run(int seconds, double fps, double cpuShare = 0.3, double gpuShare = 0.6)
    {
        double ms = 1000 / fps;
        return Enumerable.Repeat(new Frame(ms, cpuShare * ms, gpuShare * ms, true), (int)(seconds * fps));
    }

    static SensorSample S(double t, double? gpu = 70, string[]? limits = null, double? disk = 5,
        double? ramFree = 8, string? top = null, double? topCpu = null) =>
        new(t, 30, gpu, 60, limits ?? [], disk, ramFree, top, topCpu);

    static List<SensorSample> Sensors(int seconds, Func<int, SensorSample>? special = null) =>
        Enumerable.Range(0, seconds).Select(t => special?.Invoke(t) ?? S(t)).ToList();

    static SessionRecord Analyze(IEnumerable<Frame> frames, List<SensorSample> sensors) =>
        SessionAnalyzer.Analyze("Dota 2", "dota2.exe", Start, frames.ToList(), sensors, "RTX");

    [Fact]
    public void Thermal_limit_wins_over_gpu_load_and_dip_seconds_merge()
    {
        var frames = Run(40, 100).Concat(Run(5, 40)).Concat(Run(20, 100));
        var sensors = Sensors(65, t => t is >= 40 and < 45 ? S(t, gpu: 99, limits: ["Лимит температуры"]) : null!);
        var dip = Assert.Single(Analyze(frames, sensors).Dips);
        Assert.Equal("gpu-thermal", dip.Cause);
        Assert.Equal(40, dip.AtS);
        Assert.Equal(5, dip.Seconds);
        Assert.Equal(100, dip.FromFps, 1);
        Assert.Equal(40, dip.ToFps, 1);
    }

    [Fact]
    public void Power_limit_needs_high_gpu_load()
    {
        Assert.NotEqual("gpu-power", SessionAnalyzer.CauseOf([S(0, gpu: 60, limits: ["Лимит мощности"])], 0, 0).Cause);
        Assert.Equal("gpu-power", SessionAnalyzer.CauseOf([S(0, gpu: 97, limits: ["Лимит мощности"])], 0, 0).Cause);
    }

    [Fact]
    public void Disk_and_ram_causes()
    {
        Assert.Equal("disk", SessionAnalyzer.CauseOf([S(0, disk: 99)], 0, 0).Cause);
        Assert.Equal("ram", SessionAnalyzer.CauseOf([S(0, ramFree: 0.3)], 0, 0).Cause);
    }

    [Fact]
    public void Background_process_named_as_culprit()
    {
        var (cause, culprit) = SessionAnalyzer.CauseOf([S(0), S(1, top: "chrome", topCpu: 25)], 0, 0);
        Assert.Equal("background", cause);
        Assert.Equal("chrome", culprit);
    }

    [Fact]
    public void Windows_process_is_its_own_cause()
    {
        // Defender or svchost: part of Windows, so no "close it" advice
        var (cause, culprit) = SessionAnalyzer.CauseOf([S(0), S(1, top: "MsMpEng", topCpu: 25)], 0, 0);
        Assert.Equal("windows", cause);
        Assert.Equal("MsMpEng", culprit);
    }

    [Fact]
    public void Protected_process_is_never_blamed()
    {
        Assert.NotEqual("background", SessionAnalyzer.CauseOf([S(0, top: "AmneziaVPN", topCpu: 30)], 0, 0).Cause);

        var frames = Run(40, 100).Concat(Run(5, 40)).Concat(Run(20, 100));
        var sensors = Sensors(65, t => t is >= 40 and < 45 ? S(t, top: "AmneziaVPN", topCpu: 30) : null!);
        var culprit = Assert.Single(Analyze(frames, sensors).Culprits);
        Assert.Equal("AmneziaVPN", culprit.Name);
        Assert.True(culprit.Protected);
    }

    [Fact]
    public void Cpu_bound_frames_mean_cpu_cause()
    {
        var frames = Run(40, 100).Concat(Run(5, 40, cpuShare: 0.95, gpuShare: 0.3)).Concat(Run(20, 100));
        Assert.Equal("cpu", Assert.Single(Analyze(frames, Sensors(65)).Dips).Cause);
    }

    [Fact]
    public void Gpu_bound_frames_mean_gpu_cause()
    {
        var frames = Run(40, 100).Concat(Run(5, 40, cpuShare: 0.3, gpuShare: 0.97)).Concat(Run(20, 100));
        Assert.Equal("gpu", Assert.Single(Analyze(frames, Sensors(65)).Dips).Cause);
    }

    [Fact]
    public void No_frames_while_alt_tabbed_is_not_a_dip()
    {
        var frames = Run(60, 100).Append(new Frame(600_000, 0, 0, false)).Concat(Run(60, 100));
        var r = Analyze(frames, Sensors(720));
        Assert.Empty(r.Dips);
        Assert.Equal(120, r.Summary.Seconds, 0);
        Assert.Equal(Start.AddSeconds(720), r.End);
    }

    [Fact]
    public void Series_capped_at_600_points()
    {
        var r = Analyze(Run(7200, 50), Sensors(7200));
        Assert.Equal(12, r.StepS);
        Assert.Equal(600, r.Fps.Count);
        Assert.Equal(600, r.Gpu.Count);
        Assert.Equal(50, r.Fps[0]!.Value, 1);
        Assert.Equal(70, r.Gpu[599]!.Value, 1);
    }

    [Fact]
    public void Advice_ordered_by_frequency_and_capped()
    {
        Dip D(string cause) => new(0, 1, 100, 50, cause, null);
        var calm = FrameMath.Summarize(Run(60, 100).ToList());
        var dips = new[] { D("disk"), D("gpu"), D("gpu"), D("gpu"), D("ram"), D("ram"), D("unknown"), D("unknown"), D("unknown"), D("unknown") };
        Assert.Equal(["gpu", "ram", "disk"], SessionAnalyzer.AdviceFor(dips, calm));

        var shaky = calm with { StuttersPerMin = 6, CpuBoundPct = 70 };
        Assert.Equal(["gpu", "stutters", "cpu-bound"], SessionAnalyzer.AdviceFor([D("gpu")], shaky));
    }

    [Fact]
    public void Id_from_start_and_exe()
    {
        Assert.Equal("20261208-183634-dota2", SessionAnalyzer.IdFor(Start, "Dota2.exe"));
        Assert.Equal("20261208-183634-game", SessionAnalyzer.IdFor(Start, "Игра.exe"));
    }

    [Fact]
    public void A_lasting_drop_does_not_hide_the_dips_inside_it()
    {
        // a menu at 240 FPS, then a match at 140 with two real dips
        var frames = Run(60, 240).Concat(Run(300, 140)).Concat(Run(3, 50)).Concat(Run(300, 140)).Concat(Run(3, 50)).Concat(Run(300, 140));
        var dips = Analyze(frames, Sensors(966)).Dips;
        Assert.All(dips, d => Assert.InRange(d.Seconds, 1, 20));
        Assert.Contains(dips, d => d.AtS is >= 358 and <= 361 && d.ToFps < 60);
        Assert.Contains(dips, d => d.AtS is >= 661 and <= 664 && d.ToFps < 60);
    }

    [Fact]
    public void A_frame_cap_is_not_a_cpu_limit()
    {
        // the game sleeps in its own limiter, and PresentMon counts that as CPU work
        var r = Analyze(Run(60, 120, cpuShare: 0.98, gpuShare: 0.3).Concat(Run(300, 165, cpuShare: 0.98, gpuShare: 0.3)), Sensors(360));
        Assert.True(r.Summary.CpuBoundPct < 5, $"cpu {r.Summary.CpuBoundPct}");
        Assert.True(r.Summary.CappedPct > 95, $"capped {r.Summary.CappedPct}");
        Assert.DoesNotContain("cpu-bound", r.Advice);
        Assert.DoesNotContain("cpu", r.Advice);
    }

    [Fact]
    public void A_real_cpu_limit_is_still_said()
    {
        var rnd = new Random(3);
        var frames = Enumerable.Range(0, 300).SelectMany(_ => Run(1, rnd.Next(110, 160), cpuShare: 0.98, gpuShare: 0.3));
        var r = Analyze(frames, Sensors(300));
        Assert.True(r.Summary.CpuBoundPct > 95, $"cpu {r.Summary.CpuBoundPct}");
        Assert.Equal(0, r.Summary.CappedPct);
        Assert.Contains(r.Advice, a => a is "cpu" or "cpu-bound");
    }
}
