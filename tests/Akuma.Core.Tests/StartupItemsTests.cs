using Akuma.Core.Background;
using Akuma.Core.Tweaks;

namespace Akuma.Core.Tests;

public sealed class StartupItemsTests : IDisposable
{
    const string Approved = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    readonly string _dir = Path.Combine(Path.GetTempPath(), "akuma-startup-" + Guid.NewGuid().ToString("N"));
    readonly FakeSystem _sys = new();
    readonly TweakEngine _e;

    public StartupItemsTests() =>
        _e = new TweakEngine(_sys, new Journal(Path.Combine(_dir, "journal.json")), () => new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    static StartupEntry Run(string name, string command) =>
        new("run:HKCU:" + name, name, command, StartupSource.Run, StartupScope.User, new StartupApprovedAction(Approved, name, CommandLine.ExePath(command)));

    [Fact]
    public void Disable_then_revert_restores_missing_value()
    {
        var t = StartupItems.ToTweak(Run("Discord", @"C:\Users\u\AppData\Local\Discord\Update.exe --processStart Discord.exe"));
        _e.Apply(t);
        Assert.Equal(StartupApprovedAction.Disabled, _sys[t.Actions[0]].Value);
        Assert.Equal(TweakState.Applied, _e.Status(t).State);
        _e.Revert(t);
        Assert.Null(_sys[t.Actions[0]].Value);
        Assert.Equal(TweakState.NotApplied, _e.Status(t).State);
    }

    [Fact]
    public void Disabled_by_task_manager_shows_disabled_and_enables_without_journal()
    {
        var t = StartupItems.ToTweak(Run("Steam", @"""C:\Program Files (x86)\Steam\steam.exe"" -silent"));
        _sys[t.Actions[0]] = new(true, "03000000B0A1C2D3E4F50607");
        var s = _e.Status(t);
        Assert.Equal(TweakState.Applied, s.State);
        Assert.False(s.CanRevert);
        _e.Restore(t);
        Assert.Null(_sys[t.Actions[0]].Value);
        Assert.Equal(TweakState.NotApplied, _e.Status(t).State);
        Assert.False(_e.Status(t).CanRevert); // no journal: the next disable and enable must turn it on again
        _e.Apply(t);
        _e.Restore(t);
        Assert.Null(_sys[t.Actions[0]].Value);
    }

    [Fact]
    public void Restore_reverts_what_akuma_changed()
    {
        var t = StartupItems.ToTweak(Run("Discord", @"C:\D\Discord.exe"));
        _sys[t.Actions[0]] = new(true, "060000000000000000000000");
        _e.Apply(t);
        _e.Restore(t);
        Assert.Equal("060000000000000000000000", _sys[t.Actions[0]].Value);
        Assert.False(_e.Status(t).CanRevert);
    }

    [Theory]
    [InlineData(@"""""C:\Program Files\AmneziaVPN\AmneziaVPN.exe""""")]   // a task path that was stored in quotes
    [InlineData(@"wscript.exe ""C:\Program Files\VPN-Lock\start.vbs""")]
    [InlineData(@"cmd.exe /c ""C:\Tools\Happ\run.bat""")]
    [InlineData(@"""C:\Program Files\Steam\steam.exe"" ; ""C:\Program Files\AmneziaVPN\AmneziaVPN.exe""")] // second task action
    public void Protected_program_anywhere_in_the_command_is_protected(string command)
    {
        var e = new StartupEntry(@"task:\Autorun", "Autorun", command, StartupSource.Task, StartupScope.Machine,
            new TaskAction(@"\Autorun", false, true, command));
        Assert.True(StartupItems.IsProtected(e));
        Assert.Throws<InvalidOperationException>(() => _e.Apply(StartupItems.ToTweak(e)));
        Assert.Empty(_sys.Writes);
    }

    [Fact]
    public void Task_command_strips_stored_quotes_and_joins_actions() =>
        Assert.Equal(@"""C:\A b\a.exe"" -x ; ""C:\B\b.exe""",
            WindowsStartup.TaskCommand([(@"""C:\A b\a.exe""", "-x"), (@"C:\B\b.exe", "")]));

    [Theory]
    [InlineData("Замок.lnk")]
    [InlineData("鬼の錠.lnk")] // outside the Russian code page too: fails with any ANSI path, not only on English Windows
    public void Shortcut_target_is_read(string name)
    {
        Directory.CreateDirectory(_dir);
        var lnk = Path.Combine(_dir, name);
        // Cyrillic on purpose: the CI runner is an English Windows, where the old WScript.Shell path lost the name
        Akuma.Core.Setup.ShellLink.Create(lnk, @"C:\Program Files\VPN-Lock\VPN-Lock.exe", @"C:\", "", "--tray");
        Assert.Equal(@"""C:\Program Files\VPN-Lock\VPN-Lock.exe"" --tray", WindowsStartup.ShortcutCommand(lnk));
    }

    [Fact]
    public void Enabled_marker_06_counts_as_enabled()
    {
        var t = StartupItems.ToTweak(Run("X", @"C:\X\x.exe"));
        _sys[t.Actions[0]] = new(true, "060000000000000000000000");
        Assert.Equal(TweakState.NotApplied, _e.Status(t).State);
    }

    [Fact]
    public void Protected_run_value_is_refused_before_any_change()
    {
        var e = Run("Amnezia", @"""C:\Program Files\AmneziaVPN\AmneziaVPN.exe"" --autostart");
        Assert.True(StartupItems.IsProtected(e));
        Assert.Throws<InvalidOperationException>(() => _e.Apply(StartupItems.ToTweak(e)));
        Assert.Empty(_sys.Writes);
    }

    [Fact]
    public void Vpn_lock_task_is_protected()
    {
        var e = new StartupEntry(@"task:\VPN-замок", "VPN-замок", @"C:\Program Files\VPN-Lock\VPN-Lock.exe", StartupSource.Task, StartupScope.Machine,
            new TaskAction(@"\VPN-замок", false, true));
        Assert.True(StartupItems.IsProtected(e));
        Assert.Throws<InvalidOperationException>(() => _e.Apply(StartupItems.ToTweak(e)));
    }

    [Fact]
    public void View_maps_status()
    {
        var e = Run("Discord", @"C:\D\Discord.exe");
        var t = StartupItems.ToTweak(e);
        _e.Apply(t);
        var v = StartupItems.View(e, _e.Status(t), "Discord Inc.");
        Assert.False(v.Enabled);
        Assert.True(v.CanRevert);
        Assert.False(v.Protected);
        Assert.Equal("Discord Inc.", v.Publisher);
        Assert.Equal("startup:run:HKCU:Discord", t.Id);
    }
}
