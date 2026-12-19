using Akuma.Core.Tweaks;
using Microsoft.Win32;

namespace Akuma.Core.Tests;

/// <summary>The on/off mark on the real registry, in a throwaway HKCU key.</summary>
public sealed class StartupApprovedTests : IDisposable
{
    readonly string _sub = @"Software\Akuma\Test-" + Guid.NewGuid().ToString("N");
    readonly WindowsSystemState _s = new();
    StartupApprovedAction Mark => new(@"HKCU\" + _sub, "Discord", @"C:\D\Discord.exe");

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_sub, throwOnMissingSubKey: false);

    [Fact]
    public void Missing_mark_reads_null()
    {
        Assert.True(_s.Read(Mark).Exists);
        Assert.Null(_s.Read(Mark).Value);
    }

    [Fact]
    public void Disabled_mark_is_binary_and_null_deletes_it()
    {
        _s.Write(Mark, new(true, StartupApprovedAction.Disabled));
        using (var key = Registry.CurrentUser.OpenSubKey(_sub)!)
        {
            Assert.Equal(RegistryValueKind.Binary, key.GetValueKind("Discord"));
            Assert.Equal(new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, (byte[])key.GetValue("Discord")!);
        }
        Assert.Equal(StartupApprovedAction.Disabled, _s.Read(Mark).Value);

        _s.Write(Mark, new(true, null));
        Assert.Null(_s.Read(Mark).Value);
    }

    [Fact]
    public void Exact_bytes_come_back()
    {
        _s.Write(Mark, new(true, "02000000B0A1C2D3E4F50607"));
        Assert.Equal("02000000B0A1C2D3E4F50607", _s.Read(Mark).Value);
    }

    [Fact]
    public void Mark_of_another_kind_is_refused()
    {
        using (var key = Registry.CurrentUser.CreateSubKey(_sub)) key.SetValue("Discord", "02");
        Assert.Throws<InvalidOperationException>(() => _s.Read(Mark));
    }
}
