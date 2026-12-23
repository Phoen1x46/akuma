using System.Text.Json;
using Akuma.Core.Background;
using Akuma.Core.Bridge;
using Akuma.Core.Games;

namespace Akuma.Core.Ritual;

public sealed record RitualProgram(string Name, string Path);

/// <summary>A ritual in progress: what to give back when it is lifted.</summary>
public sealed record ActiveRitual(DateTimeOffset StartedAt, string? PreviousScheme, IReadOnlyList<RitualProgram> Closed);

public sealed record RitualState(IReadOnlyList<RitualProgram> Programs, bool Power, ActiveRitual? Active)
{
    public static readonly RitualState Empty = new([], true, null);
}

public sealed record RitualRun(RitualState State, IReadOnlyList<string> Closed, IReadOnlyList<string> NotClosed);

public sealed record RitualUndo(RitualState State, IReadOnlyList<string> Started, IReadOnlyList<string> Failed);

public interface IRitualSystem
{
    IReadOnlyList<RitualProgram> Running();
    /// <summary>Closes every process of that name; false when some are still running.</summary>
    bool Close(string name, string expectedPath);
    /// <summary>Starts a program for the signed-in user, without administrator rights.</summary>
    void Launch(string path);
    string? ActiveScheme();
    IReadOnlyList<string> Schemes();
    void SetScheme(string guid);
}

/// <summary>
/// «Ритуал перед игрой»: closes the background programs the user picked and switches to the High performance power plan;
/// «Снять ритуал» gives both back. What to give back is on disk (ritual.json) before anything changes,
/// so lifting works even after Akuma was closed in the middle.
/// </summary>
public sealed class Ritual
{
    public const string HighPerformance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    private readonly string _path;
    private readonly IRitualSystem _sys;
    private readonly Func<DateTimeOffset> _now;

    public RitualState State { get; private set; } = RitualState.Empty;

    public Ritual(string path, IRitualSystem sys, Func<DateTimeOffset> now)
    {
        (_path, _sys, _now) = (path, sys, now);
        if (!File.Exists(path)) return;
        try { State = JsonSerializer.Deserialize<RitualState>(File.ReadAllText(path), BridgeRouter.Json) ?? RitualState.Empty; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _locked = true; } // locked by an antivirus: read later, never overwritten blindly
        catch (JsonException)
        {
            try { File.Move(path, Path.Combine(Path.GetDirectoryName(path)!, $"ritual.broken-{DateTime.Now:yyyyMMdd-HHmmss}.json"), overwrite: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _locked = true; }
        }
        State = State with { Programs = State.Programs ?? [], Active = State.Active is { } a ? a with { Closed = a.Closed ?? [] } : null };
    }

    public bool HighPerformanceAvailable => _sys.Schemes().Contains(HighPerformance, StringComparer.OrdinalIgnoreCase);

    public RitualState Add(RitualProgram p)
    {
        if (IsProtected(p))
            throw new InvalidOperationException("Akuma не трогает защищённые программы");
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        if (SessionAnalyzer.IsWindowsPart(p.Name) || ProcessGroups.IsShared(p.Name) || p.Path.StartsWith(windows, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Это часть Windows — закрывать её не нужно");
        if (State.Programs.Any(x => Same(x.Name, p.Name))) return State;
        return Save(State with { Programs = [.. State.Programs, p] });
    }

    public RitualState Remove(string name) => Save(State with { Programs = State.Programs.Where(x => !Same(x.Name, name)).ToList() });

    public RitualState SetPower(bool on) => Save(State with { Power = on });

    public RitualRun Start()
    {
        if (State.Active is not null) throw new InvalidOperationException("Ритуал уже начат");
        string? previous = null;
        if (State.Power && HighPerformanceAvailable && _sys.ActiveScheme() is { } active && !Same(active, HighPerformance))
            previous = active;
        Save(State with { Active = new ActiveRitual(_now(), previous, []) }); // what to give back is on disk first

        if (previous is not null) _sys.SetScheme(HighPerformance);

        var running = _sys.Running();
        var closed = new List<string>();
        var notClosed = new List<string>();
        // a hand-edited ritual.json is checked again: a protected program is never closed
        foreach (var p in State.Programs.Where(p => !IsProtected(p) && running.Any(r => Same(r.Name, p.Name))))
        {
            if (SessionAnalyzer.IsWindowsPart(p.Name) || ProcessGroups.IsShared(p.Name)
                || running.Any(r => Same(r.Name, p.Name) && !Same(r.Path, p.Path)))
            {
                notClosed.Add(p.Name);
                continue;
            }
            // written down before it is closed: a crash in between, or a program that ends only half of its processes,
            // still leaves something to start again
            var before = State.Active!.Closed;
            Save(State with { Active = State.Active with { Closed = [.. before, p] } });
            if (_sys.Close(p.Name, p.Path)) { closed.Add(p.Name); continue; }
            notClosed.Add(p.Name);
            int Count(IEnumerable<RitualProgram> list) => list.Count(r => Same(r.Path, p.Path));
            if (Count(_sys.Running()) >= Count(running)) Save(State with { Active = State.Active with { Closed = before } }); // nothing was closed
        }
        return new(State, closed, notClosed);
    }

    public RitualUndo Stop()
    {
        var active = State.Active ?? throw new InvalidOperationException("Ритуал не начат");
        var started = new List<string>();
        var failed = new List<string>();
        // a plan the user deleted meanwhile must not keep the ritual (and the closed programs) stuck forever
        if (active.PreviousScheme is { } scheme)
        {
            try { _sys.SetScheme(scheme); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { failed.Add("план питания"); }
        }
        foreach (var p in active.Closed ?? [])
        {
            try { _sys.Launch(p.Path); started.Add(p.Name); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { failed.Add(p.Name); }
        }
        return new(Save(State with { Active = null }), started, failed);
    }

    static bool IsProtected(RitualProgram p) => ProtectedNames.IsProtected(p.Name) || ProtectedNames.IsProtectedPath(p.Path);

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private readonly bool _locked;

    private RitualState Save(RitualState s)
    {
        if (_locked) throw new InvalidOperationException("Файл ритуала занят другой программой — перезапусти Akuma");
        SafeFile.Write(_path, JsonSerializer.Serialize(s, BridgeRouter.Json));
        return State = s;
    }
}
