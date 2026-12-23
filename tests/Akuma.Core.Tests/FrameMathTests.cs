using Akuma.Core.Games;

namespace Akuma.Core.Tests;

public class FrameMathTests
{
    static Frame F(double ms) => new(ms, 0, 0, true);
    static IEnumerable<Frame> Many(int n, double ms) => Enumerable.Repeat(F(ms), n);

    [Fact]
    public void Steady_60fps()
    {
        var s = FrameMath.Summarize(Many(3600, 16.667).ToList());
        Assert.Equal(60, s.AvgFps, 1);
        Assert.Equal(60, s.Low1Fps, 1);
        Assert.Equal(0, s.Stutters);
        Assert.Equal(100, s.Smoothness);
        Assert.Equal("S", s.Rank);
        Assert.Equal(60, s.Seconds, 0);
    }

    [Fact]
    public void Spikes_count_once_and_drag_low1()
    {
        var frames = Many(500, 10).Append(F(60)).Concat(Many(500, 10))
            .Append(F(40)).Append(F(40)).Concat(Many(500, 10)).ToList();
        var s = FrameMath.Summarize(frames);
        Assert.Equal(2, s.Stutters);
        Assert.Equal([500, 1001], FrameMath.StutterIndexes(frames));
        Assert.True(s.Low1Fps < 0.7 * s.AvgFps);
    }

    [Fact]
    public void Small_jitter_at_high_fps_is_not_stutter()
    {
        var frames = Enumerable.Range(0, 2000).Select(i => F(i % 2 == 0 ? 6.9 : 14)).ToList();
        Assert.Equal(0, FrameMath.Summarize(frames).Stutters);
    }

    [Fact]
    public void Minimized_gap_is_excluded()
    {
        var frames = Many(600, 10).Append(F(120_000)).Concat(Many(600, 10)).ToList();
        var s = FrameMath.Summarize(frames);
        Assert.Equal(12, s.Seconds, 1);
        Assert.Equal(100, s.AvgFps, 1);
        Assert.Equal(0, s.Stutters);
    }

    [Theory]
    [InlineData(0.70, 100, 0, 100)]
    [InlineData(0.50, 100, 2, 87)]
    [InlineData(0.27, 148, 30, 0)]
    public void Smoothness_formula(double ratio, double avg, double perMin, int expected)
    {
        Assert.Equal(expected, FrameMath.Smoothness(ratio * avg, avg, perMin));
    }

    [Theory]
    [InlineData(100, "S")]
    [InlineData(90, "S")]
    [InlineData(89, "A")]
    [InlineData(75, "A")]
    [InlineData(74, "B")]
    [InlineData(60, "B")]
    [InlineData(40, "C")]
    [InlineData(39, "D")]
    [InlineData(0, "D")]
    public void Rank_thresholds(int smoothness, string rank)
    {
        Assert.Equal(rank, FrameMath.Rank(smoothness));
    }

    [Fact]
    public void Bound_percentages()
    {
        var gpu = Enumerable.Repeat(new Frame(10, 2, 9.5, true), 50);
        var cpu = Enumerable.Repeat(new Frame(10, 9.5, 2, true), 50);
        var s = FrameMath.Summarize(gpu.Concat(cpu).ToList());
        Assert.Equal(50, s.GpuBoundPct, 1);
        Assert.Equal(50, s.CpuBoundPct, 1);
    }

    [Fact]
    public void Buckets_per_second()
    {
        var b = FrameMath.Buckets(Many(100, 10).Concat(Many(50, 20)).ToList());
        Assert.Equal([100.0, 50.0], b.Select(x => x.Fps));
        Assert.Equal([0, 1], b.Select(x => x.Second));
        Assert.Equal(20, b[1].WorstMs);
    }

    [Fact]
    public void Buckets_leave_gaps_empty()
    {
        var b = FrameMath.Buckets(Many(100, 10).Append(F(3_000)).Concat(Many(100, 10)).ToList());
        Assert.Equal(5, b.Count);
        Assert.Equal([100.0, null, null, null, 100.0], b.Select(x => x.Fps));
    }

    [Fact]
    public void Empty_input()
    {
        var s = FrameMath.Summarize([]);
        Assert.Equal(0, s.AvgFps);
        Assert.Equal(0, s.Frames);
        Assert.Equal("D", s.Rank);
        Assert.Empty(FrameMath.Buckets([]));
    }

    [Fact]
    public void A_whole_evening_does_not_overflow_the_average()
    {
        // 3.6 h at 165 FPS: int 1000 * 2_150_000 does not fit
        var s = FrameMath.Summarize(Enumerable.Repeat(new Frame(1000.0 / 165, 1, 1, true), 2_150_000).ToList());
        Assert.Equal(165, s.AvgFps, 1);
        Assert.Equal("S", s.Rank);
    }

    [Fact]
    public void Stutters_match_a_plain_median_of_the_last_60_frames()
    {
        var rnd = new Random(7);
        var frames = Enumerable.Range(0, 20_000).Select(_ => new Frame(
            rnd.Next(200) switch { 0 => 0, 1 => 1500, < 8 => 40 + rnd.NextDouble() * 80, _ => Math.Round(5 + rnd.NextDouble() * 6, 1) }, 0, 0, true)).ToList();
        var expected = new List<int>();
        var window = new List<double>();
        bool inStutter = false;
        for (int i = 0; i < frames.Count; i++)
        {
            double ms = frames[i].FrameMs;
            if (ms <= 0 || ms > FrameMath.PauseMs) { inStutter = false; continue; }
            var sorted = window.Order().ToList();
            int n = sorted.Count;
            double m = n == 0 ? 0 : n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2;
            bool slow = n >= 10 && ms > Math.Max(2 * m, m + 10);
            if (slow && !inStutter) expected.Add(i);
            inStutter = slow;
            if (n == 60) window.RemoveAt(0);
            window.Add(ms);
        }
        Assert.NotEmpty(expected);
        Assert.Equal(expected, FrameMath.StutterIndexes(frames));
    }
}
