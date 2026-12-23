namespace Akuma.Core.Tweaks;

public enum TweakCategory { Games, System, Privacy, Network, Services }
public enum Risk { Low, Medium, High }
public enum Restart { None, SignOut, Reboot }
public enum WinVer { Both, Win10, Win11 }
public enum StartMode { Automatic, AutomaticDelayed, Manual, Disabled }
public enum RegKind { Dword, String }

/// <summary>One change a tweak makes. <see cref="Key"/> is unique inside its tweak and names its saved state in the journal.</summary>
public abstract record TweakAction
{
    public abstract bool NeedsAdmin { get; }
    public abstract string Key { get; }

    /// <summary>Whether the state <paramref name="now"/> already is <paramref name="goal"/>.</summary>
    public virtual bool Same(string? now, string? goal) => string.Equals(now, goal, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// A registry value. Path starts with HKCU\ or HKLM\; a DWORD is kept as a decimal string; Default null = no value.
/// AbsentIsDefault: no value also counts as untouched, although Windows itself may set Default.
/// With <paramref name="Item"/> the value is an «a=1;b=2;» list and only that item is read and set; the rest is kept.
/// </summary>
public sealed record RegistryAction(string Path, string Name, RegKind Kind, string Target, string? Default, string? Item = null,
    bool AbsentIsDefault = false) : TweakAction
{
    // HKCU\Software\Policies is ACL-protected: only administrators may write there
    public override bool NeedsAdmin => Path.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase)
        || Path.StartsWith(@"HKCU\Software\Policies", StringComparison.OrdinalIgnoreCase);
    public override string Key => Item is null ? $@"reg:{Path}\{Name}" : $@"reg:{Path}\{Name}:{Item}";
}

/// <summary>A service start mode; Disabled also stops the service. Program: its command line, checked against the protected list.</summary>
public sealed record ServiceAction(string Name, StartMode Target, StartMode Default, string? Program = null) : TweakAction
{
    public override bool NeedsAdmin => true;
    public override string Key => $"svc:{Name}";
}

/// <summary>
/// The «on/off» mark Task Manager keeps for a startup program under …\Explorer\StartupApproved\Run|Run32|StartupFolder.
/// Value: the REG_BINARY bytes in hex, null — no mark (on). An odd first byte means off; the rest is a time stamp,
/// so only on/off is compared, and the exact bytes are what the journal brings back.
/// </summary>
public sealed record StartupApprovedAction(string ApprovedPath, string Name, string? Program) : TweakAction
{
    public const string Disabled = "030000000000000000000000";

    public override bool NeedsAdmin => ApprovedPath.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase);
    public override string Key => $@"approved:{ApprovedPath}\{Name}";
    public override bool Same(string? now, string? goal) => IsEnabled(now) == IsEnabled(goal);

    public static bool IsEnabled(string? hex) => hex is null || hex.Length < 2 || (Convert.ToByte(hex[..2], 16) & 1) == 0;
}

/// <summary>A Task Scheduler task, path like \Microsoft\Windows\...\Name.</summary>
public sealed record TaskAction(string Path, bool Enabled, bool DefaultEnabled, string? Program = null) : TweakAction
{
    public override bool NeedsAdmin => true;
    public override string Key => $"task:{Path}";
}

/// <summary>
/// What one action looks like on this PC. Registry: Value (null — no value). Service: Value = StartMode name, Running.
/// Task: Value "True"/"False". Exists=false — no such service or task here (registry always exists).
/// </summary>
public sealed record ActionState(bool Exists, string? Value, bool? Running = null);

public sealed record Tweak(
    string Id, TweakCategory Category, Risk Risk, bool Expert, WinVer Windows, Restart Restart,
    string Title, string What, string Effect, string? Warning, IReadOnlyList<TweakAction> Actions)
{
    public bool NeedsAdmin => Actions.Any(a => a.NeedsAdmin);
}
