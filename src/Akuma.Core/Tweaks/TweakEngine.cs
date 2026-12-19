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
        bool atDefault = present.All(x => x.Action.Same(x.Now.Value, DefaultOf(x.Action).Value));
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

    public TweakStatus Revert(Tweak t)
    {
        var entry = journal.Get(t.Id) ?? throw new InvalidOperationException("Нечего откатывать");
        Guard(t);
        foreach (var a in t.Actions.Reverse())
            if (entry.Before.TryGetValue(a.Key, out var before)) sys.Write(a, before);
        journal.Remove(t.Id);
        return Status(t);
    }

    private TweakStatus Change(Tweak t, Func<TweakAction, ActionState> goal, bool remember = true)
    {
        Guard(t);
        var present = t.Actions.Select(a => (Action: a, Before: sys.Read(a))).Where(x => x.Before.Exists).ToList();
        bool created = false;
        if (remember && journal.Get(t.Id) is null && present.Count > 0)
        {
            journal.Put(new JournalEntry(t.Id, now(), present.ToDictionary(x => x.Action.Key, x => x.Before)));
            created = true;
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
                if (created) journal.Remove(t.Id);
                if (errors.Count > 1) throw new AggregateException(failure.Message, errors);
                throw;
            }
        }
        return Status(t);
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
