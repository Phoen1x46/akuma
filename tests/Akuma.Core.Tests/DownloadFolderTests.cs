using System.Diagnostics;
using System.Security.Principal;
using Akuma.Core.Drivers;

namespace Akuma.Core.Tests;

public sealed class DownloadFolderTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "akuma-dl-" + Guid.NewGuid().ToString("N"));

    public DownloadFolderTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        var link = Path.Combine(_root, "Akuma");
        if (Directory.Exists(link) && new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(link);
        Directory.Delete(_root, true);
    }

    [Fact]
    public void Junction_anywhere_on_the_way_is_refused()
    {
        var elsewhere = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        var link = Path.Combine(_root, "Akuma");
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{elsewhere}\"") { CreateNoWindow = true, UseShellExecute = false })!)
            p.WaitForExit();
        Assert.True(new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint));

        var ex = Assert.Throws<InvalidOperationException>(() => DownloadFolder.Prepare(Path.Combine(link, "downloads")));
        Assert.Equal("Папка загрузок подменена ссылкой — загрузка отменена", ex.Message);
        Assert.False(Directory.Exists(Path.Combine(elsewhere, "downloads")));
    }

    [Fact]
    public void Folder_owned_by_an_ordinary_user_is_refused()
    {
        var mine = Directory.CreateDirectory(Path.Combine(_root, "Akuma", "downloads")).FullName; // owner: this (non-elevated) user
        if (DownloadFolder.TrustedOwner(WindowsIdentity.GetCurrent().Owner)) return; // tests run elevated: nothing to check
        var ex = Assert.Throws<InvalidOperationException>(() => DownloadFolder.Prepare(mine));
        Assert.Equal($"Папку «{Path.Combine(_root, "Akuma")}» создала не Akuma — удали её и повтори загрузку", ex.Message);
    }

    [Theory]
    [InlineData("S-1-5-32-544", true)]  // Administrators
    [InlineData("S-1-5-18", true)]      // SYSTEM
    [InlineData("S-1-5-32-545", false)] // Users
    [InlineData("S-1-5-21-1-2-3-1001", false)]
    public void Trusted_owners(string sid, bool trusted) =>
        Assert.Equal(trusted, DownloadFolder.TrustedOwner(new SecurityIdentifier(sid)));

    [Fact]
    public void Default_place_is_program_data() =>
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Akuma", "downloads"), DownloadFolder.Default);
}
