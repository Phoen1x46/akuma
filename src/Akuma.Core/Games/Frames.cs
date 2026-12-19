namespace Akuma.Core.Games;

/// <summary>Один кадр из PresentMon: время кадра и сколько из него были заняты процессор и видеокарта.</summary>
public readonly record struct Frame(double FrameMs, double CpuBusyMs, double GpuBusyMs, bool Displayed);

public sealed record FrameSummary(
    int Frames, double Seconds, double AvgFps, double Low1Fps, double Low01Fps,
    double MedianMs, double P99Ms, int Stutters, double StuttersPerMin,
    int Smoothness, string Rank, double GpuBoundPct, double CpuBoundPct);

/// <summary>Секунда сессии; null — в эту секунду кадров не было (игра свёрнута, загрузка).</summary>
public sealed record SecondBucket(int Second, double? Fps, double? WorstMs, double? MedianMs);

public static class FrameMath
{
    /// <summary>Кадр длиннее секунды — не кадр игры, а пауза (свёрнуто, загрузка); в метрики не идёт.</summary>
    public const double PauseMs = 1000;
    const int StutterWindow = 60;
    const int StutterMinHistory = 10;
    const double BoundShare = 0.85;

    public static FrameSummary Summarize(IReadOnlyList<Frame> frames)
    {
        var play = frames.Where(f => f.FrameMs > 0 && f.FrameMs <= PauseMs).ToList();
        if (play.Count == 0) return new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, Rank(0), 0, 0);

        double totalMs = play.Sum(f => f.FrameMs);
        double seconds = totalMs / 1000;
        double avg = 1000 * play.Count / totalMs;
        var sorted = play.Select(f => f.FrameMs).OrderByDescending(x => x).ToArray();
        double low1 = LowFps(sorted, 0.01), low01 = LowFps(sorted, 0.001);
        int stutters = StutterIndexes(frames).Count;
        double perMin = stutters / (seconds / 60);
        int smooth = Smoothness(low1, avg, perMin);

        return new(play.Count, seconds, avg, low1, low01,
            Percentile(sorted, 0.5), Percentile(sorted, 0.99), stutters, perMin, smooth, Rank(smooth),
            100.0 * play.Count(GpuBound) / play.Count,
            100.0 * play.Count(CpuBound) / play.Count);
    }

    /// <summary>Кадр упёрся в видеокарту: она была занята ≥ 85 % времени кадра.</summary>
    public static bool GpuBound(Frame f) => f.GpuBusyMs >= BoundShare * f.FrameMs;

    /// <summary>Кадр упёрся в процессор: видеокарта ждала, а процессор был занят ≥ 85 % времени кадра.</summary>
    public static bool CpuBound(Frame f) => !GpuBound(f) && f.CpuBusyMs >= BoundShare * f.FrameMs;

    /// <summary>Индексы первых кадров каждого рывка: кадр длиннее max(2·m, m + 10 мс), m — медиана 60 предыдущих кадров.</summary>
    public static IReadOnlyList<int> StutterIndexes(IReadOnlyList<Frame> frames)
    {
        var result = new List<int>();
        var window = new Queue<double>(StutterWindow);
        bool inStutter = false;
        for (int i = 0; i < frames.Count; i++)
        {
            double ms = frames[i].FrameMs;
            if (ms <= 0 || ms > PauseMs) { inStutter = false; continue; }
            bool slow = false;
            if (window.Count >= StutterMinHistory)
            {
                double m = Median(window);
                slow = ms > Math.Max(2 * m, m + 10);
            }
            if (slow && !inStutter) result.Add(i);
            inStutter = slow;
            if (window.Count == StutterWindow) window.Dequeue();
            window.Enqueue(ms);
        }
        return result;
    }

    public static IReadOnlyList<SecondBucket> Buckets(IReadOnlyList<Frame> frames)
    {
        var bySecond = new SortedDictionary<int, List<double>>();
        double t = 0;
        foreach (var f in frames)
        {
            if (f.FrameMs > 0 && f.FrameMs <= PauseMs)
            {
                int s = (int)(t / 1000);
                if (!bySecond.TryGetValue(s, out var list)) bySecond[s] = list = [];
                list.Add(f.FrameMs);
            }
            t += Math.Max(0, f.FrameMs);
        }
        if (bySecond.Count == 0) return [];

        int last = bySecond.Keys.Last();
        var result = new List<SecondBucket>(last + 1);
        for (int s = 0; s <= last; s++)
        {
            if (bySecond.TryGetValue(s, out var ms))
                result.Add(new(s, 1000 * ms.Count / ms.Sum(), ms.Max(), Median(ms)));
            else
                result.Add(new(s, null, null, null));
        }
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

    static double Median(IEnumerable<double> values)
    {
        var a = values.ToArray();
        Array.Sort(a);
        int mid = a.Length / 2;
        return a.Length % 2 == 1 ? a[mid] : (a[mid - 1] + a[mid]) / 2;
    }
}
