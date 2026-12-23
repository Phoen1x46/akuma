using Akuma.Core.Games;

namespace Akuma.Core.Tweaks;

/// <summary>Reads and sets the state of one tweak action on this PC (the real registry, services and tasks, or a fake in tests).</summary>
public interface ISystemState
{
    ActionState Read(TweakAction a);
    /// <summary>Sets exactly this state: registry Value null deletes the value; a service with Running set is started or stopped.</summary>
    void Write(TweakAction a, ActionState s);
}

public enum TweakState { Applied, Partial, NotApplied, Unavailable }

public sealed record TweakStatus(string Id, TweakState State, bool CanRevert, bool AtDefault, DateTimeOffset? AppliedAt);

/// <summary>
/// Applies, resets and reverts tweaks. Every change goes through the journal first: the state before Akuma first touched
/// a tweak is saved, and «Откатить» returns exactly that. A failure halfway puts back what was already changed.
/// </summary>
public sealed class TweakEngine(ISystemState sys, Journal journal, Func<DateTimeOffset> now)
{
    public static ActionState TargetOf(TweakAction a) => a switch
    {
        RegistryAction r => new(true, r.Target),
        ServiceAction s => new(true, s.Target.ToString(), s.Target == StartMode.Disabled ? false : null),
        TaskAction k => new(true, k.Enabled.ToString()),
        StartupApprovedAction => new(true, StartupApprovedAction.Disabled),
        _ => throw new NotSupportedException(a.GetType().Name),
    };

    public static ActionState DefaultOf(TweakAction a) => a switch
    {
        RegistryAction r => new(true, r.Default),
        // a service that Windows starts by itself is started again, not left stopped until reboot
        ServiceAction s => new(true, s.Default.ToString(), s.Default switch
        {
            StartMode.Disabled => false,
            StartMode.Automatic or StartMode.AutomaticDelayed => true,
            _ => null,
        }),
        TaskAction k => new(true, k.DefaultEnabled.ToString()),
        StartupApprovedAction => new(true, null),
        _ => throw new NotSupportedException(a.GetType().Name),
    };

    public TweakStatus Status(Tweak t)
    {
        var entry = journal.Get(t.Id);
        List<(TweakAction Action, ActionState Now)> present;
        // a setting Windows will not let us read (or of an unexpected kind) makes the tweak unavailable, not the whole list
        try { present = t.Actions.Select(a => (Action: a, Now: sys.Read(a))).Where(x => x.Now.Exists).ToList(); }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or IOException)
        { return new(t.Id, TweakState.Unavailable, entry is not null, false, entry?.At); }
        if (present.Count == 0) return new(t.Id, TweakState.Unavailable, entry is not null, false, entry?.At);

        int matches = present.Count(x => x.Action.Same(x.Now.Value, TargetOf(x.Action).Value));
        var state = matches == present.Count ? TweakState.Applied : matches == 0 ? TweakState.NotApplied : TweakState.Partial;
        bool atDefault = present.All(x => x.Action.Same(x.Now.Value, DefaultOf(x.Action).Value)
            || x is { Now.Value: null, Action: RegistryAction { AbsentIsDefault: true } });
        return new(t.Id, state, entry is not null, atDefault, entry?.At);
    }

    public TweakStatus Apply(Tweak t) => Change(t, TargetOf);

    public TweakStatus ResetToDefault(Tweak t) => Change(t, DefaultOf);

    /// <summary>
    /// «Включить» / «Вернуть» of startup items and services: brings back what Akuma changed; what Akuma did not change
    /// (turned off in Task Manager, by another tweaker) goes to the default without a journal entry, so no stale
    /// «before» is left to be written back by a later revert.
    /// </summary>
    public TweakStatus Restore(Tweak t) => journal.Get(t.Id) is not null ? Revert(t) : Change(t, DefaultOf, remember: false);

    /// <summary>
    /// Puts back everything that can be put back. A part that no longer exists (a service removed by an update) is skipped, and a
    /// part that fails does not stop the others: it stays in the journal for the next try. The protection list is not asked:
    /// giving back what Akuma itself changed is allowed even for a program protected since then.
    /// </summary>
    public TweakStatus Revert(Tweak t)
    {
        var entry = journal.Get(t.Id) ?? throw new InvalidOperationException("Нечего откатывать");
        var left = new Dictionary<string, ActionState>();
        var errors = new List<Exception>();
        foreach (var a in t.Actions.Reverse())
        {
            if (!entry.Before.TryGetValue(a.Key, out var before)) continue;
            try { if (sys.Read(a).Exists) sys.Write(a, before); }
            catch (Exception ex) { errors.Add(ex); left[a.Key] = before; }
        }
        if (errors.Count == 0)
        {
            journal.Remove(t.Id);
            return Status(t);
        }
        journal.Put(entry with { Before = left });
        throw new AggregateException(errors[0].Message, errors);
    }

    private TweakStatus Change(Tweak t, Func<TweakAction, ActionState> goal, bool remember = true)
    {
        Guard(t);
        var present = t.Actions.Select(a => (Action: a, Before: sys.Read(a))).Where(x => x.Before.Exists).ToList();
        var known = journal.Get(t.Id);
        // the first state seen is the one to return to; parts that appeared since (a service Windows brought back) are added
        var unknown = present.Where(x => known?.Before.ContainsKey(x.Action.Key) != true).ToList();
        bool written = remember && unknown.Count > 0;
        if (written)
        {
            var before = known?.Before.ToDictionary() ?? [];
            foreach (var x in unknown) before[x.Action.Key] = x.Before;
            journal.Put(new JournalEntry(t.Id, known?.At ?? now(), before));
        }

        for (int i = 0; i < present.Count; i++)
        {
            try { sys.Write(present[i].Action, goal(present[i].Action)); }
            catch (Exception failure)
            {
                var errors = new List<Exception> { failure };
                // the failing action is put back too: it may have half-happened (start mode set, stop timed out)
                for (int j = i; j >= 0; j--)
                {
                    try { sys.Write(present[j].Action, present[j].Before); }
                    catch (Exception ex) { errors.Add(ex); }
                }
                // the way back is forgotten only when everything really is as it was
                if (written && present.Take(i + 1).All(x => IsNow(x.Action, x.Before)))
                {
                    if (known is null) journal.Remove(t.Id);
                    else journal.Put(known);
                }
                if (errors.Count > 1) throw new AggregateException(failure.Message, errors);
                throw;
            }
        }
        return Status(t);
    }

    private bool IsNow(TweakAction a, ActionState s)
    {
        try { var now = sys.Read(a); return now.Value == s.Value && now.Running == s.Running; }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or IOException) { return false; }
    }

    /// <summary>Check configured exclusions and mandatory service safeguards before applying changes.</summary>
    private static void Guard(Tweak t)
    {
        bool bad = t.Actions.Any(a => a switch
        {
            ServiceAction s => ProtectedNames.IsProtectedService(s.Name) || ProtectedNames.IsProtectedCommand(s.Program),
            TaskAction k => ProtectedNames.IsProtected(k.Path) || ProtectedNames.IsProtectedCommand(k.Program),
            RegistryAction r => ProtectedNames.IsProtected(r.Path),
            StartupApprovedAction s => ProtectedNames.IsProtected(s.Name) || ProtectedNames.IsProtectedCommand(s.Program),
            _ => true,
        });
        if (bad) throw new InvalidOperationException("Akuma не трогает защищённые программы");
    }
}
