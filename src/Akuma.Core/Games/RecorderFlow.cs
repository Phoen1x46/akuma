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
/// <paramref name="elapsed"/> is a clock nobody can set back: the time of day may change during a match.
/// </summary>
public sealed class RecorderFlow(IFrameFeed feed, Func<double, SensorSample> sample, SessionStore store,
    Func<DateTimeOffset> now, string? gpuName, Func<bool>? inFront = null, Func<TimeSpan>? elapsed = null)
{
    public const double MinSeconds = 60;
    const double LiveWindowMs = 60_000;
    static readonly TimeSpan FocusCheck = TimeSpan.FromMilliseconds(100);
    /// <summary>A swapchain silent for this long is not the one on screen.</summary>
    const double StaleSeconds = 2;

    public event Action<LiveStatus>? Live;

    /// <summary>PresentMon was refused (Akuma runs without administrator rights): no more attempts until restart.</summary>
    public bool AdminMissing { get; private set; }

    readonly List<SessionRecord> _unsaved = [];

    /// <summary>Matches the disk refused (no space, a locked folder), kept in memory for <see cref="SaveAgain"/>.</summary>
    public int Unsaved => _unsaved.Count;

    /// <summary>Tries the kept matches once more; returns those that are on disk now.</summary>
    public IReadOnlyList<SessionRecord> SaveAgain()
    {
        var saved = _unsaved.Where(TrySave).ToList();
        _unsaved.RemoveAll(saved.Contains);
        return saved;
    }

    bool TrySave(SessionRecord record)
    {
        try { store.Save(record); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>One swapchain: its frames and when (seconds from the session start) its first and last frames arrived.</summary>
    sealed class Chain(double first)
    {
        public readonly List<Frame> Frames = [];
        public readonly double First = first;
        public double Last = first;
        /// <summary>Time drawn while the game was not in front, waiting to become one pause frame.</summary>
        double _hiddenMs;
        readonly List<Frame> _hidden = [];

        public void Hide(Frame f)
        {
            _hiddenMs += Math.Max(0, f.FrameMs);
            if (_hiddenMs <= FrameMath.PauseMs) _hidden.Add(f);
        }

        public void Flush()
        {
            if (_hiddenMs > FrameMath.PauseMs) Frames.Add(Pause(_hiddenMs));
            else Frames.AddRange(_hidden); // the focus only blinked: a pause of a second would stretch the match
            _hidden.Clear();
            _hiddenMs = 0;
        }
    }

    public async Task<SessionRecord?> RecordAsync(int pid, string game, string exe, CancellationToken ct, string? path = null)
    {
        if (AdminMissing) return null;

        var chains = new List<Chain>();
        var current = new Dictionary<string, Chain>(); // by swapchain address
        var sensors = new List<SensorSample>();
        var clock = elapsed ?? (() => now() - DateTimeOffset.UnixEpoch);
        DateTimeOffset? start = null;
        TimeSpan zero = default, lastTick = default, lastFocusCheck = TimeSpan.MinValue;
        double lastFrame = 0;
        bool focused = true;

        var result = await feed.RunAsync(pid, (name, frame) =>
        {
            var t = clock();
            if (start is null) (start, zero, lastTick) = (now(), t, t);
            double sec = (t - zero).TotalSeconds;
            // Windows gives the address of a closed swapchain to a new one: it is another chain if somebody else drew meanwhile
            if (!current.TryGetValue(name, out var chain) || sec - chain.Last > StaleSeconds && lastFrame > chain.Last)
                chains.Add(current[name] = chain = new Chain(sec));
            chain.Last = lastFrame = sec;

            if (inFront is not null && (lastFocusCheck == TimeSpan.MinValue || t - lastFocusCheck >= FocusCheck)) (focused, lastFocusCheck) = (inFront(), t);
            if (focused) { chain.Flush(); chain.Frames.Add(frame); }
            else chain.Hide(frame);

            if (t - lastTick < TimeSpan.FromSeconds(1)) return;
            lastTick = t;
            sensors.Add(sample(sec) with { T = sec });
            // the main chain of those still drawing: after a change of resolution the old one is longer, but dead
            var live = chains.Where(c => sec - c.Last <= StaleSeconds).MaxBy(c => c.Frames.Count)!;
            Live?.Invoke(LiveOf(game, live.Frames, sec));
        }, ct);

        if (result == FeedResult.NeedsAdmin) AdminMissing = true;
        if (start is null || chains.Count == 0) return null;

        foreach (var c in chains) c.Flush();
        if (chains.All(c => c.Frames.Count == 0)) return null;
        var (frames, offset) = Join(chains);
        chains.Clear(); current.Clear(); // the joined list holds the frames now: the chains' copies can go before the analysis needs memory
        if (FrameMath.PlaySeconds(frames) < MinSeconds) return null; // a plain sum, not a second full analysis
        // the session starts with its first chain: sensors move onto that timeline
        var aligned = sensors.Select(s => s with { T = s.T - offset }).Where(s => s.T >= 0).ToList();
        var record = SessionAnalyzer.Analyze(game, exe, start.Value.AddSeconds(offset), frames, aligned, gpuName) with { ExePath = path };
        if (TrySave(record)) return record;
        _unsaved.Add(record);
        return null;
    }

    static Frame Pause(double ms) => new(Math.Max(ms, FrameMath.PauseMs + 1), 0, 0, false);

    /// <summary>
    /// The game's frames: the set of chains that do not overlap in time with the most frames in total.
    /// An overlay drawing alongside the game is left out; a swapchain recreated after a resolution change continues
    /// the session, with the gap between them as a pause; one with under 1 % of the frames is not the game. Returns the frames and the first chain's start (s).
    /// </summary>
    static (List<Frame> Frames, double Offset) Join(IEnumerable<Chain> all)
    {
        double least = all.Sum(c => (double)c.Frames.Count) / 100;
        var chains = all.Where(c => c.Frames.Count > 0 && c.Frames.Count >= least).OrderBy(c => c.Last).ToList();
        if (chains.Count == 0) chains = [all.MaxBy(c => c.Frames.Count)!];
        var best = new (int Count, int Before)[chains.Count];
        for (int i = 0; i < chains.Count; i++)
        {
            best[i] = (chains[i].Frames.Count, -1);
            for (int j = 0; j < i; j++)
                if (chains[j].Last <= chains[i].First && best[j].Count + chains[i].Frames.Count > best[i].Count)
                    best[i] = (best[j].Count + chains[i].Frames.Count, j);
        }
        var seq = new List<Chain>();
        for (int i = Array.IndexOf(best, best.MaxBy(b => b.Count)); i >= 0; i = best[i].Before) seq.Insert(0, chains[i]);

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
            var f = frames[i - 1];
            if (f.FrameMs > FrameMath.PauseMs) break; // a pause is not a slow frame
            i--;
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
