using Akuma.Core.Setup;

namespace Akuma.Core.Tests;

sealed class FakeEntry : IUninstallEntry
{
    public Dictionary<string, object>? Values;
    public string? Version() => Values?["DisplayVersion"] as string;
    public void Write(IReadOnlyDictionary<string, object> values) => Values = new(values);
    public void Delete() => Values = null;
}

public sealed class InstallerTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "akuma-setup-" + Guid.NewGuid().ToString("N"));
    readonly SetupPaths _p;
    readonly FakeEntry _entry = new();
    readonly string _source;

    public InstallerTests()
    {
        _p = new(Path.Combine(_root, "Program Files", "Akuma"), Path.Combine(_root, "Start Menu"), Path.Combine(_root, "Desktop"));
        Directory.CreateDirectory(_p.StartMenuDir);
        Directory.CreateDirectory(_p.DesktopDir);
        _source = Path.Combine(_root, "Downloads", "Akuma.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(_source)!);
        File.WriteAllText(_source, "new build");
    }

    public void Dispose() => Directory.Delete(_root, true);

    string Exe => Path.Combine(_p.InstallDir, "Akuma.exe");

    [Fact]
    public void Decide_install_update_open()
    {
        Assert.Equal(Offer.Install, Installer.Decide(new(0, 8, 0), null));
        Assert.Equal(Offer.Update, Installer.Decide(new(0, 8, 0), new(0, 7, 0)));
        Assert.Equal(Offer.OpenInstalled, Installer.Decide(new(0, 8, 0), new(0, 8, 0)));
        Assert.Equal(Offer.OpenInstalled, Installer.Decide(new(0, 7, 0), new(0, 8, 0)));
        // the running exe says 0.8.0.0, the registry says "0.8.0": the same version
        Assert.Equal(Offer.OpenInstalled, Installer.Decide(new(0, 8, 0, 0), Version.Parse("0.8.0")));
        Assert.Equal(Offer.Update, Installer.Decide(new(0, 8, 1, 0), Version.Parse("0.8.0")));
        // a fixed build under the same number updates the first one; an older or the same build just opens what is installed
        Assert.Equal(Offer.Update, Installer.Decide(new(0, 9, 6, 0), Version.Parse("0.9.6"), newerBuild: true));
        Assert.Equal(Offer.OpenInstalled, Installer.Decide(new(0, 9, 6, 0), Version.Parse("0.9.6"), newerBuild: false));
        Assert.Equal(Offer.OpenInstalled, Installer.Decide(new(0, 9, 5, 0), Version.Parse("0.9.6"), newerBuild: true));
    }

    [Fact]
    public void Installed_copy_is_recognized()
    {
        Assert.True(Installer.IsInstalledCopy(Exe.ToUpperInvariant(), _p));
        Assert.False(Installer.IsInstalledCopy(_source, _p));
    }

    [Fact]
    public void Install_copies_and_writes_entry()
    {
        Installer.Install(_source, _p, desktop: true, "0.8.0", _entry);
        Assert.Equal("new build", File.ReadAllText(Exe));
        var v = _entry.Values!;
        Assert.Equal("Akuma", v["DisplayName"]);
        Assert.Equal("0.8.0", v["DisplayVersion"]);
        Assert.Equal("Akuma", v["Publisher"]);
        Assert.Equal(Exe, v["DisplayIcon"]);
        Assert.Equal(_p.InstallDir, v["InstallLocation"]);
        Assert.Equal($"\"{Exe}\" --uninstall", v["UninstallString"]);
        Assert.Equal(1, v["NoModify"]);
        Assert.Equal(1, v["NoRepair"]);
        Assert.IsType<int>(v["EstimatedSize"]);
        Assert.Equal("0.8.0", Installer.InstalledVersion(_p, _entry));
    }

    [Fact]
    public void Install_over_older_replaces()
    {
        Directory.CreateDirectory(_p.InstallDir);
        File.WriteAllText(Exe, "old build");
        Installer.Install(_source, _p, desktop: false, "0.8.0", _entry);
        Assert.Equal("new build", File.ReadAllText(Exe));
        Assert.Empty(Directory.GetFiles(_p.InstallDir, "*.new"));
    }

    [Fact]
    public void Install_over_a_running_copy_says_so()
    {
        Directory.CreateDirectory(_p.InstallDir);
        File.WriteAllText(Exe, "old build");
        using (File.Open(Exe, FileMode.Open, FileAccess.Read, FileShare.Read)) // a running exe is open like this
        {
            var ex = Assert.Throws<InvalidOperationException>(() => Installer.Install(_source, _p, false, "0.8.0", _entry));
            Assert.Equal("Akuma сейчас запущена — закрой её (значок в трее → «Выход») и нажми «Повторить»", ex.Message);
        }
        Assert.Null(_entry.Values);
    }

    [Fact]
    public void Desktop_shortcut_is_optional()
    {
        Installer.Install(_source, _p, desktop: false, "0.8.0", _entry);
        Assert.True(File.Exists(Path.Combine(_p.StartMenuDir, "Akuma.lnk")));
        Assert.False(File.Exists(Path.Combine(_p.DesktopDir, "Akuma.lnk")));
    }

    [Fact]
    public void Shortcut_points_to_installed_exe()
    {
        Installer.Install(_source, _p, desktop: true, "0.8.0", _entry);
        Assert.Equal(Exe, ShellLink.TargetOf(Path.Combine(_p.StartMenuDir, "Akuma.lnk")), ignoreCase: true);
        Assert.Equal(Exe, ShellLink.TargetOf(Path.Combine(_p.DesktopDir, "Akuma.lnk")), ignoreCase: true);
    }

    [Fact]
    public void Uninstall_removes_entry_and_own_shortcuts_only()
    {
        Installer.Install(_source, _p, desktop: false, "0.8.0", _entry);
        string foreign = Path.Combine(_p.DesktopDir, "Akuma.lnk"); // the user's own shortcut to some other Akuma
        ShellLink.Create(foreign, _source, Path.GetDirectoryName(_source)!, "моя");
        string dir = Installer.Uninstall(_p, _entry);
        Assert.Equal(_p.InstallDir, dir);
        Assert.Null(_entry.Values);
        Assert.False(File.Exists(Path.Combine(_p.StartMenuDir, "Akuma.lnk")));
        Assert.True(File.Exists(foreign));
    }

    [Fact]
    public void Remove_command_only_for_install_dir()
    {
        string cmd = Installer.RemoveFolderCommand(_p.InstallDir, _p);
        Assert.Contains($"rmdir /s /q \"{_p.InstallDir}\"", cmd);
        Assert.Contains($"\"{Path.Combine(Environment.SystemDirectory, "PING.EXE")}\"", cmd); // never a ping planted in the working folder
        Assert.Contains($"if not exist \"{_p.InstallDir}\" exit", cmd); // keeps trying while this exe is still running
        Assert.Throws<InvalidOperationException>(() => Installer.RemoveFolderCommand(Path.GetDirectoryName(_p.InstallDir)!, _p));
        Assert.Throws<InvalidOperationException>(() => Installer.RemoveFolderCommand(_p.InstallDir + "\\..", _p));
    }

    [Fact]
    public void Remove_command_waits_for_the_running_exe() // runs the real cmd, on the temporary folder only
    {
        Installer.Install(_source, _p, desktop: false, "0.8.0", _entry);
        var running = File.Open(Exe, FileMode.Open, FileAccess.Read, FileShare.Read); // like the uninstaller still on screen
        using var cmd = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, "cmd.exe"), Installer.RemoveFolderCommand(_p.InstallDir, _p))
        { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory })!;
        Thread.Sleep(4500);
        Assert.True(File.Exists(Exe)); // still held: the first tries failed, cmd keeps going
        running.Dispose();
        Assert.True(cmd.WaitForExit(15000));
        Assert.False(Directory.Exists(_p.InstallDir));
    }

    [Fact]
    public void Download_mark_is_not_copied()
    {
        File.WriteAllText(_source + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3");
        Installer.Install(_source, _p, desktop: false, "0.8.0", _entry);
        Assert.False(File.Exists(Exe + ":Zone.Identifier"));
    }

    [Fact]
    public void Entry_without_exe_is_not_installed()
    {
        Installer.Install(_source, _p, desktop: false, "0.8.0", _entry);
        File.Delete(Exe); // removed by hand, the registry entry stayed
        Assert.Null(Installer.InstalledVersion(_p, _entry));
    }
}
