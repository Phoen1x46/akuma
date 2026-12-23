namespace Akuma.Core.Games;

/// <summary>Один кадр из PresentMon: время кадра и сколько из него были заняты процессор и видеокарта.</summary>
public readonly record struct Frame(double FrameMs, double CpuBusyMs, double GpuBusyMs, bool Displayed);

public sealed record FrameSummary(
    int Frames, double Seconds, double AvgFps, double Low1Fps, double Low01Fps,
    double MedianMs, double P99Ms, int Stutters, double StuttersPerMin,
    int Smoothness, string Rank, double GpuBoundPct, double CpuBoundPct, double CappedPct = 0);

/// <summary>Секунда сессии; null — в эту секунду кадров не было (игра свёрнута, загрузка).</summary>
public sealed record SecondBucket(int Second, double? Fps, double? WorstMs, double? MedianMs);

public static class FrameMath
{
    /// <summary>Кадр длиннее секунды — не кадр игры, а пауза (свёрнуто, загрузка); в метрики не идёт.</summary>
    public const double PauseMs = 1000;
    const int StutterWindow = 60;
    const int StutterMinHistory = 10;
    const double BoundShare = 0.85;

    static bool IsPlay(Frame f) => f.FrameMs > 0 && f.FrameMs <= PauseMs;

    /// <summary>Seconds of real play (pauses left out), without a full analysis.</summary>
    public static double PlaySeconds(IReadOnlyList<Frame> frames)
    {
        double ms = 0;
        for (int i = 0; i < frames.Count; i++) if (IsPlay(frames[i])) ms += frames[i].FrameMs;
        return ms / 1000;
    }

    // one pass over the frames and one array of frame times: a two-hour session at 240 FPS is 1.7 million frames,
    // and a copied list of them per step used to triple the memory at the end of a session
    /// <param name="held">seconds held by a frame cap (see <see cref="Held"/>): waiting for the cap is not work of the CPU</param>
    public static FrameSummary Summarize(IReadOnlyList<Frame> frames, bool[]? held = null)
    {
        int count = 0, gpuBound = 0, cpuBound = 0, capped = 0;
        double totalMs = 0, t = 0;
        for (int i = 0; i < frames.Count; i++)
        {
            var f = frames[i];
            int second = (int)(t / 1000);
            t += Math.Max(0, f.FrameMs);
            if (!IsPlay(f)) continue;
            count++;
            totalMs += f.FrameMs;
            if (GpuBound(f)) gpuBound++;
            else if (held is not null && second < held.Length && held[second]) capped++;
            else if (CpuBound(f)) cpuBound++;
        }
        if (count == 0) return new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, Rank(0), 0, 0);

        var sorted = new double[count];
        for (int i = 0, k = 0; i < frames.Count; i++) if (IsPlay(frames[i])) sorted[k++] = frames[i].FrameMs;
        Array.Sort(sorted);
        Array.Reverse(sorted);

        double seconds = totalMs / 1000;
        double avg = 1000.0 * count / totalMs; // not «1000 * count»: that overflows after 2.1 million frames, 3.6 h at 165 FPS
        double low1 = LowFps(sorted, 0.01), low01 = LowFps(sorted, 0.001);
        int stutters = StutterIndexes(frames).Count;
        double perMin = stutters / (seconds / 60);
        int smooth = Smoothness(low1, avg, perMin);

        return new(count, seconds, avg, low1, low01,
            Percentile(sorted, 0.5), Percentile(sorted, 0.99), stutters, perMin, smooth, Rank(smooth),
            100.0 * gpuBound / count,
            100.0 * cpuBound / count,
            100.0 * capped / count);
    }

    /// <summary>
    /// Seconds held by a frame cap. PresentMon counts the sleep inside a game's own limiter as CPU work, so a game resting at its
    /// cap looks 100 % CPU-bound. A cap shows as many seconds at exactly the same FPS (in real matches 44–77 % of them,
    /// against at most 35 % when the CPU really is the limit); there may be two, one for the lobby and one for the match.
    /// </summary>
    public static bool[] Held(IReadOnlyList<SecondBucket> seconds)
    {
        var held = new bool[seconds.Count];
        var fps = seconds.Where(s => s.Fps is not null).Select(s => s.Fps!.Value).ToArray();
        if (fps.Length < 60) return held;
        Array.Sort(fps);
        int Below(double v) { int i = Array.BinarySearch(fps, v); if (i < 0) return ~i; while (i > 0 && fps[i - 1] >= v) i--; return i; }
        var caps = fps.Where(v => Below(v * 1.002) - Below(v * 0.998) >= 0.15 * fps.Length).ToArray();
        if (caps.Length < 0.4 * fps.Length) return held;
        for (int i = 0; i < held.Length; i++)
        {
            if (seconds[i].Fps is not double v) continue;
            // a second with one late frame falls just short of the cap and is still held by it
            held[i] = caps.Any(c => v >= 0.97 * c && v <= 1.002 * c);
        }
        return held;
    }

    /// <summary>Кадр упёрся в видеокарту: она была занята ≥ 85 % времени кадра.</summary>
    public static bool GpuBound(Frame f) => f.GpuBusyMs >= BoundShare * f.FrameMs;

    /// <summary>Кадр упёрся в процессор: видеокарта ждала, а процессор был занят ≥ 85 % времени кадра.</summary>
    public static bool CpuBound(Frame f) => !GpuBound(f) && f.CpuBusyMs >= BoundShare * f.FrameMs;

    /// <summary>Индексы первых кадров каждого рывка: кадр длиннее max(2·m, m + 10 мс), m — медиана 60 предыдущих кадров.</summary>
    public static IReadOnlyList<int> StutterIndexes(IReadOnlyList<Frame> frames)
    {
        var result = new List<int>();
        // the last frame times, in order of arrival and sorted: sorting them anew for every frame took most of the time
        // of saving a long session, and at a Windows shutdown there are only seconds for that
        var ring = new double[StutterWindow];
        var sorted = new double[StutterWindow];
        int n = 0, oldest = 0;
        bool inStutter = false;
        for (int i = 0; i < frames.Count; i++)
        {
            double ms = frames[i].FrameMs;
            if (ms <= 0 || ms > PauseMs) { inStutter = false; continue; }
            bool slow = false;
            if (n >= StutterMinHistory)
            {
                double m = n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2;
                slow = ms > Math.Max(2 * m, m + 10);
            }
            if (slow && !inStutter) result.Add(i);
            inStutter = slow;
            if (n == StutterWindow)
            {
                int gone = Array.BinarySearch(sorted, 0, n, ring[oldest]);
                Array.Copy(sorted, gone + 1, sorted, gone, --n - gone);
            }
            int at = Array.BinarySearch(sorted, 0, n, ms);
            if (at < 0) at = ~at;
            Array.Copy(sorted, at, sorted, at + 1, n++ - at);
            sorted[at] = ring[oldest] = ms;
            oldest = (oldest + 1) % StutterWindow;
        }
        return result;
    }

    public static IReadOnlyList<SecondBucket> Buckets(IReadOnlyList<Frame> frames)
    {
        // frames come in time order: one second is gathered at a time in a reused buffer,
        // instead of keeping every frame time of the session in per-second lists
        var result = new List<SecondBucket>();
        var current = new List<double>();
        int second = -1;
        void Flush()
        {
            if (current.Count == 0) return;
            while (result.Count < second) result.Add(new(result.Count, null, null, null)); // seconds without frames
            double sum = 0, max = 0;
            foreach (var ms in current) { sum += ms; max = Math.Max(max, ms); }
            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(current);
            result.Add(new(second, 1000 * current.Count / sum, max, MedianInPlace(span)));
            current.Clear();
        }
        double t = 0;
        foreach (var f in frames)
        {
            if (f.FrameMs > 0 && f.FrameMs <= PauseMs)
            {
                int s = (int)(t / 1000);
                if (s != second) { Flush(); second = s; }
                current.Add(f.FrameMs);
            }
            t += Math.Max(0, f.FrameMs);
        }
        Flush();
        return result;
    }

    public static int Smoothness(double low1Fps, double avgFps, double stuttersPerMin)
    {
        if (avgFps <= 0) return 0;
        double score = 100 - 4 * stuttersPerMin - 100 * Math.Max(0, 0.55 - low1Fps / avgFps);
        return (int)Math.Clamp(Math.Round(score, MidpointRounding.AwayFromZero), 0, 100);
    }

    public static string Rank(int smoothness) => smoothness switch
    {
        >= 90 => "S",
        >= 75 => "A",
        >= 60 => "B",
        >= 40 => "C",
        _ => "D",
    };

    /// <summary>FPS по среднему худших share кадров (sortedDesc — времена кадров по убыванию).</summary>
    static double LowFps(double[] sortedDesc, double share)
    {
        int n = Math.Max(1, (int)Math.Ceiling(sortedDesc.Length * share));
        return 1000 / sortedDesc.Take(n).Average();
    }

    /// <summary>Перцентиль времени кадра методом ближайшего ранга (sortedDesc — по убыванию).</summary>
    static double Percentile(double[] sortedDesc, double p)
    {
        int rank = (int)Math.Ceiling(p * sortedDesc.Length);
        return sortedDesc[sortedDesc.Length - Math.Max(1, rank)];
    }

    static double MedianInPlace(Span<double> a)
    {
        a.Sort();
        int mid = a.Length / 2;
        return a.Length % 2 == 1 ? a[mid] : (a[mid - 1] + a[mid]) / 2;
    }

    static double Median(IEnumerable<double> values)
    {
        var a = values.ToArray();
        Array.Sort(a);
        int mid = a.Length / 2;
        return a.Length % 2 == 1 ? a[mid] : (a[mid - 1] + a[mid]) / 2;
    }
}
