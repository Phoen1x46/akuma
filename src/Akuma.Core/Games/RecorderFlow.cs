namespace Akuma.Core.Games;

/// <summary>Source of frames for one process (PresentMon in the app, a fake in tests). Returns how the capture ended.</summary>
public interface IFrameFeed
{
    Task<FeedResult> RunAsync(int pid, Action<string, Frame> onFrame, CancellationToken ct);
}

public enum FeedResult { Ended, NeedsAdmin, Failed }

/// <summary>What the title bar badge and the mini-widget show while a game is being recorded.</summary>
public sealed record LiveStatus(string Game, double Fps, double Low1Fps, int Seconds);

/// <summary>
/// Records one game session: frames from the feed, sensors once a second, then analysis and saving.
/// The clock is read when frames arrive, so tests drive time with the frames themselves.
/// <paramref name="inFront"/> says whether the game is the foreground window: frames drawn behind other windows
/// (a borderless game keeps presenting while you browse) are one pause, not a long dip.
/// </summary>
public sealed class RecorderFlow(IFrameFeed feed, Func<double, SensorSample> sample, SessionStore store,
    Func<DateTimeOffset> now, string? gpuName, Func<bool>? inFront = null)
{
    public const double MinSeconds = 60;
    const double LiveWindowMs = 60_000;
    static readonly TimeSpan FocusCheck = TimeSpan.FromMilliseconds(100);

    public event Action<LiveStatus>? Live;

    /// <summary>PresentMon was refused (Akuma runs without administrator rights): no more attempts until restart.</summary>
    public bool AdminMissing { get; private set; }

    /// <summary>One swapchain: its frames and when (seconds from the session start) its first and last frames arrived.</summary>
    sealed class Chain(double first)
    {
        public readonly List<Frame> Frames = [];
        public readonly double First = first;
        public double Last = first;
        /// <summary>Time drawn while the game was not in front, waiting to become one pause frame.</summary>
        public double HiddenMs;

        public void Flush()
        {
            if (HiddenMs <= 0) return;
            Frames.Add(Pause(HiddenMs));
            HiddenMs = 0;
        }
    }

    public async Task<SessionRecord?> RecordAsync(int pid, string game, string exe, CancellationToken ct)
    {
        if (AdminMissing) return null;

        var chains = new Dictionary<string, Chain>();
        var sensors = new List<SensorSample>();
        DateTimeOffset? start = null;
        var lastTick = DateTimeOffset.MinValue;
        var lastFocusCheck = DateTimeOffset.MinValue;
        bool focused = true;

        var result = await feed.RunAsync(pid, (name, frame) =>
        {
            var t = now();
            if (start is null) (start, lastTick) = (t, t);
            double sec = (t - start.Value).TotalSeconds;
            if (!chains.TryGetValue(name, out var chain)) chains[name] = chain = new Chain(sec);
            chain.Last = sec;

            if (inFront is not null && t - lastFocusCheck >= FocusCheck) (focused, lastFocusCheck) = (inFront(), t);
            if (focused) { chain.Flush(); chain.Frames.Add(frame); }
            else chain.HiddenMs += Math.Max(0, frame.FrameMs);

            if (t - lastTick < TimeSpan.FromSeconds(1)) return;
            lastTick = t;
            sensors.Add(sample(sec) with { T = sec });
            Live?.Invoke(LiveOf(game, Largest(chains).Frames, sec));
        }, ct);

        if (result == FeedResult.NeedsAdmin) AdminMissing = true;
        if (start is null || chains.Count == 0) return null;

        foreach (var c in chains.Values) c.Flush();
        var (frames, offset) = Join(chains.Values);
        chains.Clear(); // the joined list holds the frames now: the chains' copies can go before the analysis needs memory
        if (FrameMath.PlaySeconds(frames) < MinSeconds) return null; // a plain sum, not a second full analysis
        // the session starts with its first chain: sensors move onto that timeline
        var aligned = sensors.Select(s => s with { T = s.T - offset }).Where(s => s.T >= 0).ToList();
        var record = SessionAnalyzer.Analyze(game, exe, start.Value.AddSeconds(offset), frames, aligned, gpuName);
        store.Save(record);
        return record;
    }

    static Frame Pause(double ms) => new(Math.Max(ms, FrameMath.PauseMs + 1), 0, 0, false);

    static Chain Largest(Dictionary<string, Chain> chains) => chains.Values.MaxBy(c => c.Frames.Count)!;

    /// <summary>
    /// The game's frames: the set of chains that do not overlap in time with the most frames in total.
    /// An overlay drawing alongside the game is left out; a swapchain recreated after a resolution change continues
    /// the session, with the gap between them as a pause. Returns the frames and the first chain's start (s).
    /// </summary>
    static (List<Frame> Frames, double Offset) Join(IEnumerable<Chain> all)
    {
        var chains = all.Where(c => c.Frames.Count > 0).OrderBy(c => c.Last).ToList();
        var best = new (int Count, List<Chain> Seq)[chains.Count];
        for (int i = 0; i < chains.Count; i++)
        {
            best[i] = (chains[i].Frames.Count, [chains[i]]);
            for (int j = 0; j < i; j++)
                if (chains[j].Last <= chains[i].First && best[j].Count + chains[i].Frames.Count > best[i].Count)
                    best[i] = (best[j].Count + chains[i].Frames.Count, [.. best[j].Seq, chains[i]]);
        }
        var seq = best.MaxBy(b => b.Count).Seq;

        var frames = new List<Frame>(seq.Sum(c => c.Frames.Count) + seq.Count);
        for (int k = 0; k < seq.Count; k++)
        {
            if (k > 0)
            {
                double gapMs = (seq[k].First - seq[k - 1].Last) * 1000 - seq[k].Frames[0].FrameMs;
                if (gapMs > FrameMath.PauseMs) frames.Add(Pause(gapMs));
            }
            frames.AddRange(seq[k].Frames);
        }
        double offset = Math.Max(0, seq[0].First - seq[0].Frames[0].FrameMs / 1000);
        return (frames, offset);
    }

    /// <summary>FPS of the last second and 1 % low of the last minute of the main chain.</summary>
    static LiveStatus LiveOf(string game, List<Frame> frames, double seconds)
    {
        int i = frames.Count;
        double ms = 0, lastSecondMs = 0;
        int lastSecondCount = 0;
        while (i > 0 && ms < LiveWindowMs)
        {
            var f = frames[--i];
            if (f.FrameMs > FrameMath.PauseMs) break;
            ms += f.FrameMs;
            if (lastSecondMs < 1000) { lastSecondMs += f.FrameMs; lastSecondCount++; }
        }
        double fps = lastSecondMs > 0 ? 1000 * lastSecondCount / lastSecondMs : 0;
        int n = frames.Count - i;
        // cheap 1 % low (runs every second during a game): mean of the worst 1 % frame times
        double low1 = n == 0 ? 0 : 1000 / frames.Skip(i).Select(f => f.FrameMs)
            .OrderByDescending(x => x).Take(Math.Max(1, (int)Math.Ceiling(n * 0.01))).Average();
        return new LiveStatus(game, Math.Round(fps, 1), Math.Round(low1, 1), (int)seconds);
    }
}
