using System.Diagnostics;
using Akuma.Core.Games;
using Akuma.Core.SystemInfo;
using Akuma.Core.Telemetry;

namespace Akuma.Host.Games;

/// <summary>
/// Watches for games all the time, the tray included: every 2 s it looks only at the foreground window (cheap WinAPI);
/// a confirmed game is recorded until its process exits. One recording at a time.
/// </summary>
internal sealed class SessionRecorder(SessionStore store)
{
    private readonly PresentMonRunner _runner = new();
    private readonly CancellationTokenSource _stop = new();
    /// <summary>Games whose capture ended while they kept running: pid and process start time (a reused pid is a new game).</summary>
    private readonly Dictionary<int, DateTime?> _finished = [];
    // how often a still-running game came back after its window vanished or it sat drawing nothing in the background
    // keyed by pid and its start time: Windows may give a closed game's pid to another program
    private readonly Dictionary<(int Pid, DateTime? Started), int> _returns = [];
    private const int MaxReturns = 20;
    private Task _loop = Task.CompletedTask;
    private volatile bool _adminMissing;
    private volatile int _gamePid;

    public LiveStatus? Current { get; private set; }
    public bool AdminMissing => _adminMissing;
    public int Launches => _runner.Launches;

    public event Action<string>? Started;
    public event Action<LiveStatus>? Live;
    /// <summary>Game name and the saved session id (null: too short or not recorded).</summary>
    public event Action<string, string?>? Ended;
    /// <summary>Something the user should know although the window may be hidden: a title and a text.</summary>
    public event Action<string, string>? Trouble;

    public void Start() => _loop = Task.Run(LoopAsync);

    /// <summary>Akuma is exiting: stops the capture and gives the recording time to be analysed and saved.</summary>
    public void Stop()
    {
        _stop.Cancel();
        try { _loop.Wait(TimeSpan.FromSeconds(15)); }
        catch (AggregateException ex) { ErrorLog.Write(ex); }
    }

    private async Task LoopAsync()
    {
        string? gpuName = HostApi.Try(() => SystemInfoReader.Read().Gpu);
        // sensors start with the first recording: an idle tray Akuma keeps no counters open
        var telemetry = new Lazy<TelemetryService>(() => new TelemetryService(
            HostApi.Try<ISystemSource>(() => new SystemSource()),
            HostApi.Try(() => NvmlGpuSource.ForAdapter(gpuName)),
            HostApi.Try<IGpuSource>(() => new PdhGpuSource(gpuName ?? ""))));
        var top = new TopProcessSampler();
        var flow = new RecorderFlow(_runner, t => Sample(telemetry.Value, top, t), store, () => DateTimeOffset.Now, gpuName,
            inFront: () => WindowsProbe.ForegroundPid() == _gamePid, elapsed: () => Stopwatch.GetElapsedTime(0));
        _runner.Blocked += () => Trouble?.Invoke("Игра не записывается", "Windows или антивирус не дали запустить PresentMon — программу, которой Akuma считает кадры.");
        long savedAgainAt = 0;
        flow.Live += s =>
        {
            Current = s;
            try { Live?.Invoke(s); }
            catch (Exception ex) { ErrorLog.Write(ex); } // the window may be closing: the recording goes on
        };

        using var probe = new WindowsProbe();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        var detector = new GameDetector();
        try
        {
            // without administrator rights PresentMon cannot work: one attempt, then the watcher stops for good
            while (!_adminMissing && await timer.WaitForNextTickAsync(_stop.Token))
            {
                try
                {
                    if (flow.Unsaved > 0 && Stopwatch.GetElapsedTime(savedAgainAt) > TimeSpan.FromSeconds(30))
                    {
                        savedAgainAt = Stopwatch.GetTimestamp();
                        foreach (var late in flow.SaveAgain()) Ended?.Invoke(late.Game, late.Id);
                    }
                    var w = probe.Foreground();
                    if (detector.Update(w, DateTimeOffset.Now) is not int pid || w is null) continue;
                    if (_finished.TryGetValue(pid, out var started) && started == StartTime(pid)) continue;
                    _finished.Remove(pid);

                    var name = WindowsProbe.Name(w.Exe, w.Path, w.Title);
                    int unsaved = flow.Unsaved;
                    _gamePid = pid;
                    Started?.Invoke(name);
                    SessionRecord? record = null;
                    try { record = await flow.RecordAsync(pid, name, w.Exe, _stop.Token, w.Path); }
                    finally
                    {
                        Current = null;
                        _gamePid = 0;
                        _adminMissing = flow.AdminMissing;
                        Ended?.Invoke(name, record?.Id);
                        record = null;
                        // a long session held hundreds of MB of frames: give them back before idling in the tray
                        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                    }
                    if (flow.Unsaved > unsaved)
                    {
                        savedAgainAt = Stopwatch.GetTimestamp();
                        Trouble?.Invoke("Матч пока не сохранён", "Нет места на диске или папка занята. Освободи место и не закрывай Akuma — она сохранит матч сама.");
                    }
                    detector = new GameDetector();
                    // the capture stopped but the game lives on: do not loop on it — unless its window only vanished for a while
                    // or it sat in the background drawing nothing; then it is recorded again once the detector sees it in front
                    // with a working window (a capture that failed, or a game that keeps coming back, is left alone)
                    // games that have closed leave no count behind
                    foreach (var gone in _returns.Keys.Where(k => !IsRunning(k.Pid) || StartTime(k.Pid) != k.Started).ToList()) _returns.Remove(gone);
                    var key = (pid, StartTime(pid));
                    bool mayReturn = _runner.LastStop is CaptureStop.Idle or CaptureStop.WindowGone && IsRunning(pid)
                                     && (_returns[key] = _returns.GetValueOrDefault(key) + 1) <= MaxReturns;
                    if (IsRunning(pid) && !mayReturn) _finished[pid] = StartTime(pid);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    ErrorLog.Write(ex);
                }
            }
        }
        catch (OperationCanceledException) { }
        finally { flow.SaveAgain(); } // the last chance before Akuma closes
    }

    private SensorSample Sample(TelemetryService telemetry, TopProcessSampler top, double t)
    {
        TelemetrySnapshot s;
        try { s = telemetry.Sample(); }
        catch (Exception ex)
        {
            ErrorLog.Write(ex); // a sensor hiccup costs one second of sensors, not the recording
            return new SensorSample(t, null, null, null, [], null, null, null, null);
        }
        var busiest = top.Sample(_gamePid);
        double? ramFree = s.RamTotalGb > 0 ? Math.Round(s.RamTotalGb - s.RamUsedGb, 2) : null;
        return new SensorSample(t, s.CpuLoadPct, s.Gpu?.LoadPct, s.Gpu?.TempC, s.Gpu?.LimitReasons ?? [], s.DiskActivePct,
            ramFree, busiest?.Name, busiest?.CpuPct);
    }

    private static DateTime? StartTime(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.StartTime;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private static bool IsRunning(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}

/// <summary>The busiest other process by CPU (share of the whole machine), measured at most every 2 s.</summary>
internal sealed class TopProcessSampler
{
    private Dictionary<int, TimeSpan> _last = [];
    private DateTime _at;
    private (string Name, double CpuPct)? _cached;

    public (string Name, double CpuPct)? Sample(int gamePid)
    {
        var now = DateTime.UtcNow;
        if (_at != default && (now - _at).TotalSeconds < 2) return _cached;

        double intervalMs = _at == default ? 0 : (now - _at).TotalMilliseconds;
        var current = new Dictionary<int, TimeSpan>();
        (int Pid, string Name, double CpuPct)? best = null;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                // Idle and System are Windows itself, not a program to close
                if (p.Id is 0 or 4 || p.Id == gamePid || p.Id == Environment.ProcessId) continue;
                TimeSpan cpu;
                try { cpu = p.TotalProcessorTime; }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { continue; }
                current[p.Id] = cpu;
                if (intervalMs > 0 && _last.TryGetValue(p.Id, out var before))
                {
                    double pct = (cpu - before).TotalMilliseconds / intervalMs / Environment.ProcessorCount * 100;
                    if (best is null || pct > best.Value.CpuPct) best = (p.Id, p.ProcessName, pct);
                }
            }
        }
        (_last, _at) = (current, now);
        // a helper inside a protected program's folder (AmneziaVPN	un2socks) is shown under that program's name
        _cached = best is { } b && b.CpuPct >= 1
            ? (ProtectedNames.Label(b.Name, WindowsProbe.ImagePath((uint)b.Pid)), Math.Round(b.CpuPct, 1)) : null;
        return _cached;
    }
}
