using Akuma.Core.Tweaks;

namespace Akuma.Core.Tests;

/// <summary>A pretend PC: action key → state. Registry values exist (empty) unless set; services and tasks exist only if set.</summary>
internal sealed class FakeSystem : ISystemState
{
    public readonly Dictionary<string, ActionState> State = [];
    public readonly List<string> Writes = [];
    public string? ThrowOn;
    /// <summary>Changes the state first, then throws: like sc config succeeding and the stop timing out.</summary>
    public string? ThrowAfterOn;

    public ActionState this[TweakAction a] { get => Read(a); set => State[a.Key] = value; }

    public string? ThrowOnRead;

    public ActionState Read(TweakAction a) =>
        a.Key == ThrowOnRead ? throw new InvalidOperationException("другой тип")
        : State.TryGetValue(a.Key, out var s) ? s : a is RegistryAction or StartupApprovedAction ? new(true, null) : new(false, null);

    public void Write(TweakAction a, ActionState s)
    {
        if (a.Key == ThrowOn) throw new UnauthorizedAccessException("нет доступа");
        Writes.Add(a.Key);
        var old = Read(a);
        State[a.Key] = s with { Running = s.Running ?? old.Running };
        if (a.Key == ThrowAfterOn) { ThrowAfterOn = null; throw new System.ServiceProcess.TimeoutException("служба не остановилась"); }
    }
}
