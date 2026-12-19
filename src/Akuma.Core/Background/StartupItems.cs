using Akuma.Core.Games;
using Akuma.Core.Tweaks;

namespace Akuma.Core.Background;

public enum StartupSource { Run, Folder, Task }
public enum StartupScope { User, Machine }

/// <summary>What the UI shows for one program that starts with Windows.</summary>
public sealed record StartupItem(
    string Id, string Name, string Command, StartupSource Source, StartupScope Scope,
    string? Publisher, bool Enabled, bool Protected, bool CanRevert);

/// <summary>
/// One program found in a startup place. Id: run:HKCU:&lt;name&gt;, run:HKLM:&lt;name&gt;, run32:HKLM:&lt;name&gt;,
/// folder:user:&lt;file&gt;, folder:common:&lt;file&gt;, task:&lt;path&gt;. <see cref="Action"/> turns it off.
/// </summary>
public sealed record StartupEntry(string Id, string Name, string Command, StartupSource Source, StartupScope Scope, TweakAction Action);

/// <summary>
/// A startup entry is a one-action tweak, so it goes through the same journal, rollback and protection as the
/// «Оптимизация» tab: «Отключить» = Apply, «Включить» = Revert (or reset to default when Akuma did not disable it).
/// </summary>
public static class StartupItems
{
    public static Tweak ToTweak(StartupEntry e) =>
        new("startup:" + e.Id, TweakCategory.System, Risk.Low, false, WinVer.Both, Restart.None, e.Name, "", "", null, [e.Action]);

    public static bool IsProtected(StartupEntry e) =>
        ProtectedNames.IsProtected(e.Name)
        || ProtectedNames.IsProtectedCommand(e.Command)
        || e.Action is TaskAction t && (ProtectedNames.IsProtectedPath(t.Path) || ProtectedNames.IsProtectedCommand(t.Program))
        || e.Action is StartupApprovedAction a && ProtectedNames.IsProtectedCommand(a.Program);

    public static StartupItem View(StartupEntry e, TweakStatus s, string? publisher) =>
        new(e.Id, e.Name, e.Command, e.Source, e.Scope, publisher, s.State != TweakState.Applied, IsProtected(e), s.CanRevert);
}
