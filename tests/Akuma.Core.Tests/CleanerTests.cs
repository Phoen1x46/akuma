using System.Diagnostics;
using Akuma.Core.Cleaning;

namespace Akuma.Core.Tests;

/// <summary>Cleaning in a throwaway folder under %TEMP%; nothing outside it is touched.</summary>
public sealed class CleanerTests : IDisposable
{
    readonly string _box = Path.Combine(Path.GetTempPath(), "akuma-clean-" + Guid.NewGuid().ToString("N"));
    readonly string _root;
    readonly string _outside;
    static readonly DateTime Now = DateTime.UtcNow;

    public CleanerTests()
    {
        _root = Directory.CreateDirectory(Path.Combine(_box, "root")).FullName;
        _outside = Directory.CreateDirectory(Path.Combine(_box, "outside")).FullName;
    }

    public void Dispose()
    {
        // remove the junction first so deleting the box never walks into its target
        var link = Path.Combine(_root, "link");
        if (Directory.Exists(link)) Directory.Delete(link);
        if (Directory.Exists(_box)) Directory.Delete(_box, true);
    }

    string File(string relative, int bytes, TimeSpan age = default)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllBytes(path, new byte[bytes]);
        System.IO.File.SetLastWriteTimeUtc(path, Now - age);
        System.IO.File.SetCreationTimeUtc(path, Now - age);
        return path;
    }

    CleanTarget Target(TimeSpan minAge = default) => new("t", [_root], minAge, false);

    [Fact]
    public void Scan_counts_only_old_files()
    {
        File("old.tmp", 1000, TimeSpan.FromDays(2));
        File("new.tmp", 3000);
        var size = Cleaner.Scan(Target(TimeSpan.FromHours(24)), Now);
        Assert.Equal(1000, size.Bytes);
        Assert.Equal(1, size.Files);
    }

    [Fact]
    public void Clean_deletes_and_keeps_root()
    {
        File("a.tmp", 100);
        File(@"sub\b.tmp", 200);
        var r = Cleaner.Clean(Target(), Now);
        Assert.Equal(300, r.Freed);
        Assert.Equal(2, r.Deleted);
        Assert.True(Directory.Exists(_root));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void Junction_is_not_followed()
    {
        var keep = Path.Combine(_outside, "keep.txt");
        System.IO.File.WriteAllText(keep, "мои документы");
        var link = Path.Combine(_root, "link");
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{_outside}\"") { CreateNoWindow = true, UseShellExecute = false })!)
            p.WaitForExit();
        Assert.True(Directory.Exists(link));

        Assert.Equal(0, Cleaner.Scan(Target(), Now).Files);
        Cleaner.Clean(Target(), Now);
        Assert.True(System.IO.File.Exists(keep));
        Assert.True(Directory.Exists(link));
    }

    [Fact]
    public void Locked_file_is_skipped_and_rest_cleaned()
    {
        var locked = File("locked.tmp", 10);
        File("free.tmp", 20);
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r = Cleaner.Clean(Target(), Now);
            Assert.Equal(1, r.Skipped);
            Assert.Equal(1, r.Deleted);
            Assert.Equal(20, r.Freed);
        }
        Assert.True(System.IO.File.Exists(locked));
    }

    [Fact]
    public void Protected_path_is_skipped()
    {
        var vpn = File(@"AmneziaVPN\log.txt", 10);
        Cleaner.Clean(Target(), Now);
        Assert.True(System.IO.File.Exists(vpn));
        Assert.Equal(0, Cleaner.Scan(Target(), Now).Files);
    }

    [Fact]
    public void Read_only_file_is_deleted()
    {
        var ro = File("ro.tmp", 10);
        System.IO.File.SetAttributes(ro, FileAttributes.ReadOnly);
        Cleaner.Clean(Target(), Now);
        Assert.False(System.IO.File.Exists(ro));
    }

    [Fact]
    public void File_root_and_missing_root()
    {
        var dump = File("MEMORY.DMP", 50);
        var t = new CleanTarget("dumps", [dump, Path.Combine(_box, "nope")], TimeSpan.Zero, false);
        Assert.Equal(50, Cleaner.Scan(t, Now).Bytes);
        Assert.Equal(50, Cleaner.Clean(t, Now).Freed);
        Assert.False(System.IO.File.Exists(dump));
    }

    [Fact]
    public void Freshly_unpacked_file_with_an_old_date_is_kept()
    {
        // installers unpack archives keeping the files' original (old) write dates
        var f = File("setup\\data.cab", 100, TimeSpan.FromDays(900));
        System.IO.File.SetCreationTimeUtc(f, Now);
        var r = Cleaner.Clean(Target(TimeSpan.FromHours(24)), Now);
        Assert.Equal(0, r.Deleted);
        Assert.True(System.IO.File.Exists(f));
    }

    [Fact]
    public void New_empty_folder_stays_and_emptied_folder_goes()
    {
        var fresh = Directory.CreateDirectory(Path.Combine(_root, "staging")).FullName;
        var old = File("old-setup\\x.tmp", 10, TimeSpan.FromDays(3));
        System.IO.File.SetCreationTimeUtc(old, Now - TimeSpan.FromDays(3));
        Cleaner.Clean(Target(TimeSpan.FromHours(24)), Now);
        Assert.True(Directory.Exists(fresh));
        Assert.False(Directory.Exists(Path.Combine(_root, "old-setup")));
    }

    [Theory]
    [InlineData("C:\\")]
    [InlineData("%USERPROFILE%")]
    [InlineData("%USERPROFILE%\\Documents")]
    [InlineData("%WINDIR%")]
    public void Dangerous_roots_are_refused(string root)
    {
        var r = Environment.ExpandEnvironmentVariables(root);
        Assert.False(Cleaner.SafeRoot(r));
        Assert.Equal(0, Cleaner.Scan(new CleanTarget("t", [r], TimeSpan.FromDays(36500), false), Now).Files);
    }

    [Fact]
    public void Junction_root_is_refused()
    {
        var link = Path.Combine(_root, "link");
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{_outside}\"") { CreateNoWindow = true, UseShellExecute = false })!.WaitForExit();
        var victim = Path.Combine(_outside, "keep.txt");
        System.IO.File.WriteAllBytes(victim, new byte[10]);
        System.IO.File.SetLastWriteTimeUtc(victim, Now - TimeSpan.FromDays(5));
        System.IO.File.SetCreationTimeUtc(victim, Now - TimeSpan.FromDays(5));
        Assert.Equal(0, Cleaner.Clean(new CleanTarget("t", [link], TimeSpan.Zero, false), Now).Deleted);
        Assert.True(System.IO.File.Exists(victim));
    }

    [Theory]
    [InlineData("C:\\Users\\u")]
    [InlineData("D:\\")]
    [InlineData("C:\\Users\\u\\Downloads")]
    [InlineData("W\\Something\\Temp")]
    [InlineData("P\\Something\\Temp")]
    public void Temp_that_is_not_a_temp_folder_is_not_cleaned(string temp) =>
        Assert.Empty(CleanCatalog.For(new CleanPaths("W", "L", "P", temp)).Single(t => t.Id == "temp").Roots);

    [Theory]
    [InlineData("C:\\Users\\u\\AppData\\Local\\Temp\\")]
    [InlineData("C:\\Temp")]
    [InlineData("D:\\tmp\\")]
    public void Usual_temp_folders_are_cleaned(string temp) =>
        Assert.Single(CleanCatalog.For(new CleanPaths("W", "L", "P", temp)).Single(t => t.Id == "temp").Roots);

    [Fact]
    public void Temp_pointed_into_program_files_is_not_cleaned()
    {
        // only looks: a real folder every Windows has, through the same door an administrator's cleaning takes
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Common Files");
        Assert.True(Directory.Exists(root));
        Assert.Equal(0, Cleaner.Scan(new CleanTarget("temp", [root], TimeSpan.Zero, false, ["W", "L", "P"]), DateTime.UtcNow.AddDays(1)).Files);
    }

    [Fact]
    public void Catalog_has_exact_targets()
    {
        var all = CleanCatalog.For(new CleanPaths("W", "L", "P", "T"));
        Assert.Equal(["temp", "wintemp", "shaders", "updates", "dumps", "reports"], all.Select(t => t.Id));
        Assert.Equal(8, all.Single(t => t.Id == "shaders").Roots.Count);
        Assert.Contains(Path.Combine("W", "MEMORY.DMP"), all.Single(t => t.Id == "dumps").Roots);
        Assert.Equal(TimeSpan.FromHours(24), all.Single(t => t.Id == "temp").MinAge);
        Assert.False(all.Single(t => t.Id == "temp").NeedsAdmin);
        Assert.True(all.Single(t => t.Id == "updates").NeedsAdmin);
    }

    [Fact]
    public void Junction_above_a_root_is_not_followed()
    {
        var local = Directory.CreateDirectory(Path.Combine(_box, "Local")).FullName;
        var elsewhere = Directory.CreateDirectory(Path.Combine(_box, "Elsewhere", "DxCache")).FullName;
        var precious = Path.Combine(elsewhere, "precious.dll");
        System.IO.File.WriteAllText(precious, "keep");
        Link(Path.Combine(local, "AMD"), Path.Combine(_box, "Elsewhere"));
        try
        {
            var shaders = CleanCatalog.For(new CleanPaths(Path.Combine(_box, "W"), local, Path.Combine(_box, "P"), Path.Combine(_box, "T"))).Single(t => t.Id == "shaders");
            Assert.Equal(0, Cleaner.Scan(shaders, DateTime.UtcNow.AddMinutes(1)).Files);
            Assert.Equal(0, Cleaner.Clean(shaders, DateTime.UtcNow.AddMinutes(1)).Deleted);
            Assert.True(System.IO.File.Exists(precious));
        }
        finally { Directory.Delete(Path.Combine(local, "AMD")); }
    }

    [Fact]
    public void A_profile_moved_to_another_place_by_a_junction_is_still_cleaned()
    {
        var real = Directory.CreateDirectory(Path.Combine(_box, "RealLocal", "AMD", "DxCache")).FullName;
        System.IO.File.WriteAllText(Path.Combine(real, "old.bin"), "x");
        var local = Path.Combine(_box, "Local");
        Link(local, Path.Combine(_box, "RealLocal"));
        try
        {
            var shaders = CleanCatalog.For(new CleanPaths(Path.Combine(_box, "W"), local, Path.Combine(_box, "P"), Path.Combine(_box, "T"))).Single(t => t.Id == "shaders");
            Assert.Equal(1, Cleaner.Clean(shaders, DateTime.UtcNow.AddMinutes(1)).Deleted);
        }
        finally { Directory.Delete(local); }
    }

    static void Link(string link, string target)
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
    }
}
