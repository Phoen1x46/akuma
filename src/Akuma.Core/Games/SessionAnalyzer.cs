using System.Globalization;

namespace Akuma.Core.Games;

/// <summary>Сенсоры за одну секунду сессии. T — секунды от начала; GpuLimits — строки ThrottleReasons.</summary>
public sealed record SensorSample(
    double T, double? CpuPct, double? GpuPct, double? GpuTempC, IReadOnlyList<string> GpuLimits,
    double? DiskPct, double? RamFreeGb, string? TopProcess, double? TopProcessCpuPct);

/// <summary>Просадка: с какой секунды, сколько длилась, с какого FPS и до какого упала, причина (код) и виновник.</summary>
public sealed record Dip(double AtS, double Seconds, double FromFps, double ToFps, string Cause, string? Culprit);

/// <param name="System">часть Windows (Защитник, svchost…): закрывать не нужно.</param>
public sealed record Culprit(string Name, double AvgCpuPct, double PeakCpuPct, bool Protected, bool System = false);

/// <param name="ExePath">where the game's exe lies: NVIDIA tells games with the same exe name apart by it; null in matches before 23.12.2026</param>
public sealed record SessionRecord(
    string Id, string Game, string Exe, DateTimeOffset Start, DateTimeOffset End, string Source,
    FrameSummary Summary, IReadOnlyList<double?> Fps, IReadOnlyList<double?> WorstMs, double StepS,
    IReadOnlyList<double?> Cpu, IReadOnlyList<double?> Gpu, IReadOnlyList<double?> GpuTemp,
    IReadOnlyList<Dip> Dips, IReadOnlyList<Culprit> Culprits, IReadOnlyList<string> Advice, string? GpuName,
    string? ExePath = null);

public static class SessionAnalyzer
{
    public const int MaxPoints = 600;
    const int HistoryS = 30, MinHistoryS = 10;

    public static SessionRecord Analyze(string game, string exe, DateTimeOffset start,
        IReadOnlyList<Frame> frames, IReadOnlyList<SensorSample> sensors, string? gpuName)
    {
        var seconds = FrameMath.Buckets(frames);
        var held = FrameMath.Held(seconds);
        var summary = FrameMath.Summarize(frames, held);
        var dips = FindDips(seconds, frames, sensors, held);
        int step = Math.Max(1, (int)Math.Ceiling(seconds.Count / (double)MaxPoints));
        int points = (seconds.Count + step - 1) / step;
        var end = start.AddSeconds(frames.Sum(f => Math.Max(0, f.FrameMs)) / 1000);

        return new SessionRecord(IdFor(start, exe), game, exe, start, end, "akuma", summary,
            Series(points, step, seconds.Select(b => (b.Second * 1.0, b.Fps)), max: false),
            Series(points, step, seconds.Select(b => (b.Second * 1.0, b.WorstMs)), max: true),
            step,
            Series(points, step, sensors.Select(s => (s.T, s.CpuPct)), max: false),
            Series(points, step, sensors.Select(s => (s.T, s.GpuPct)), max: false),
            Series(points, step, sensors.Select(s => (s.T, s.GpuTempC)), max: false),
            dips, Culprits(sensors), AdviceFor(dips, summary), gpuName);
    }

    /// <summary>
    /// Просадка — секунда, где FPS ниже 70 % медианы предыдущих 30 с (нужно ≥ 10 с истории) и упал хотя бы на 15.
    /// Соседние такие секунды сливаются. Секунды без кадров — не просадка.
    /// </summary>
    public static IReadOnlyList<Dip> FindDips(IReadOnlyList<SecondBucket> seconds, IReadOnlyList<Frame> frames, IReadOnlyList<SensorSample> sensors,
        bool[]? held = null)
    {
        var starts = new double[frames.Count];
        double t = 0;
        for (int k = 0; k < frames.Count; k++) { starts[k] = t; t += Math.Max(0, frames[k].FrameMs); }

        var dips = new List<Dip>();
        for (int i = 0; i < seconds.Count; i++)
        {
            if (seconds[i].Fps is not double fps) continue;
            if (Before(i) is not double from || !IsDip(fps, from)) continue;

            int j = i;
            double to = fps;
            // each second is measured against its own past: a menu at 240 FPS before a match at 140 is not one dip as long as the match
            while (j + 1 < seconds.Count && seconds[j + 1].Fps is double next && IsDip(next, from) && Before(j + 1) is double past && IsDip(next, past))
            {
                j++;
                to = Math.Min(to, next);
            }

            double at = seconds[i].Second, length = j - i + 1;
            int lo = LowerBound(starts, at * 1000), hi = LowerBound(starts, (at + length) * 1000);
            var inDip = frames.Skip(lo).Take(hi - lo).Where(f => f.FrameMs <= FrameMath.PauseMs).ToList();
            double cpuShare = inDip.Count == 0 || held?[i] == true ? 0 : inDip.Count(FrameMath.CpuBound) / (double)inDip.Count;
            double gpuShare = inDip.Count == 0 ? 0 : inDip.Count(FrameMath.GpuBound) / (double)inDip.Count;
            var window = sensors.Where(s => s.T >= at - 1 && s.T <= at + length + 1).ToList();
            var (cause, culprit) = CauseOf(window, cpuShare, gpuShare);

            dips.Add(new Dip(at, length, from, to, cause, culprit));
            i = j;
        }
        return dips;

        // the median FPS of the 30 s before second i; null when there is too little to compare with
        double? Before(int i)
        {
            var history = new List<double>(HistoryS);
            for (int k = Math.Max(0, i - HistoryS); k < i; k++) if (seconds[k].Fps is double v) history.Add(v);
            return history.Count < MinHistoryS ? null : Median(history);
        }
    }

    /// <summary>Причина просадки по сенсорам рядом с ней; первое совпадение по порядку важности.</summary>
    public static (string Cause, string? Culprit) CauseOf(IReadOnlyList<SensorSample> window, double cpuBoundShare, double gpuBoundShare)
    {
        if (window.Any(s => s.GpuLimits.Contains("Лимит температуры") || s.GpuLimits.Contains("Перегрев"))) return ("gpu-thermal", null);
        if (window.Any(s => s.GpuLimits.Contains("Лимит мощности") && s.GpuPct >= 90)) return ("gpu-power", null);
        if (window.Any(s => s.DiskPct >= 90)) return ("disk", null);
        if (window.Any(s => s.RamFreeGb < 0.5)) return ("ram", null);
        var bg = window
            .Where(s => s.TopProcessCpuPct >= 15 && !string.IsNullOrEmpty(s.TopProcess) && !ProtectedNames.IsProtected(s.TopProcess))
            .MaxBy(s => s.TopProcessCpuPct);
        if (bg is not null) return (IsWindowsPart(bg.TopProcess!) ? "windows" : "background", bg.TopProcess);
        if (cpuBoundShare >= 0.5) return ("cpu", null);
        if (gpuBoundShare >= 0.5 || window.Any(s => s.GpuPct >= 95)) return ("gpu", null);
        return ("unknown", null);
    }

    /// <summary>До 3 советов: причины просадок по частоте, затем частые рывки и упор в процессор.</summary>
    public static IReadOnlyList<string> AdviceFor(IReadOnlyList<Dip> dips, FrameSummary s)
    {
        var list = dips.Where(d => d.Cause != "unknown").GroupBy(d => d.Cause)
            .OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
        if (s.StuttersPerMin >= 5) list.Add("stutters");
        if (s.CpuBoundPct >= 60 && !list.Contains("cpu")) list.Add("cpu-bound");
        return list.Take(3).ToList();
    }

    public static string IdFor(DateTimeOffset start, string exe)
    {
        var slug = new string(Path.GetFileNameWithoutExtension(exe).ToLowerInvariant()
            .Where(c => c is >= 'a' and <= 'z' or >= '0' and <= '9').ToArray());
        return start.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + (slug.Length > 0 ? slug : "game");
    }

    static IReadOnlyList<Culprit> Culprits(IReadOnlyList<SensorSample> sensors) =>
        sensors.Where(s => !string.IsNullOrEmpty(s.TopProcess))
            .GroupBy(s => s.TopProcess!)
            .Select(g => new Culprit(g.Key, g.Average(s => s.TopProcessCpuPct ?? 0), g.Max(s => s.TopProcessCpuPct ?? 0),
                ProtectedNames.IsProtected(g.Key), IsWindowsPart(g.Key)))
            .Where(c => c.PeakCpuPct >= 10)
            .OrderByDescending(c => c.PeakCpuPct)
            .Take(3)
            .ToList();

    static readonly HashSet<string> WindowsParts = new(StringComparer.OrdinalIgnoreCase)
    {
        "MsMpEng", "MpDefenderCoreService", "NisSrv", "SecurityHealthService", "svchost", "dwm", "audiodg", "Memory Compression",
        "System", "Registry", "csrss", "lsass", "services", "wininit", "smss", "explorer", "SearchIndexer", "SearchHost",
        "TiWorker", "TrustedInstaller", "WmiPrvSE", "CompatTelRunner", "RuntimeBroker", "sihost", "taskhostw", "ctfmon",
        "fontdrvhost", "spoolsv", "dllhost", "conhost", "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost",
    };

    /// <summary>Процесс самой Windows: совет «закрой её» к нему не подходит.</summary>
    public static bool IsWindowsPart(string name) => WindowsParts.Contains(name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name);

    static List<double?> Series(int points, int step, IEnumerable<(double T, double? V)> values, bool max)
    {
        var groups = new List<double>[points];
        foreach (var (t, v) in values)
        {
            int i = (int)(t / step);
            if (v is null || i < 0 || i >= points) continue;
            (groups[i] ??= []).Add(v.Value);
        }
        return groups.Select(g => g is null ? (double?)null : max ? g.Max() : g.Average()).ToList();
    }

    /// <summary>Первый индекс с sorted[i] ≥ value.</summary>
    static int LowerBound(double[] sorted, double value)
    {
        int i = Array.BinarySearch(sorted, value);
        if (i < 0) return ~i;
        while (i > 0 && sorted[i - 1] >= value) i--;
        return i;
    }

    static bool IsDip(double fps, double baseFps) => fps < 0.7 * baseFps && baseFps - fps >= 15;

    static double Median(List<double> values)
    {
        values.Sort();
        int mid = values.Count / 2;
        return values.Count % 2 == 1 ? values[mid] : (values[mid - 1] + values[mid]) / 2;
    }
}
