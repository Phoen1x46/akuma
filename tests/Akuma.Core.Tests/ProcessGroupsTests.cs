using Akuma.Core.Background;

namespace Akuma.Core.Tests;

public class ProcessGroupsTests
{
    const string Win = @"C:\Windows";
    const long Mb = 1024 * 1024;

    static IReadOnlyList<ProcessGroup> Top(ProcSample[] before, ProcSample[] after) =>
        ProcessGroups.Top(before, after, intervalMs: 1000, cores: 4, selfPid: 99, windowsDir: Win);

    [Fact]
    public void Groups_sum_memory_and_cpu()
    {
        ProcSample[] before = [new(1, "chrome", @"C:\Chrome\chrome.exe", 0, 100 * Mb), new(2, "Chrome", @"C:\Chrome\chrome.exe", 0, 300 * Mb)];
        ProcSample[] after = [new(1, "chrome", @"C:\Chrome\chrome.exe", 500, 100 * Mb), new(2, "Chrome", @"C:\Chrome\chrome.exe", 1500, 300 * Mb)];
        var g = Assert.Single(Top(before, after));
        Assert.Equal(400 * Mb, g.MemoryBytes);
        Assert.Equal(50, g.Cpu, 3);
        Assert.Equal(2, g.Count);
        Assert.False(g.Protected);
        Assert.False(g.Windows);
    }

    [Theory]
    [InlineData(@"D:\Other\test.exe", false)]
    [InlineData(null, false)]
    [InlineData(@"C:\Windows\test.exe", true)]
    public void Ambiguous_group_has_no_ritual_target(string? other, bool windows)
    {
        var row = Assert.Single(Top([], [new(11, "test", @"C:\A\test.exe", 0, Mb), new(12, "test", other, 0, Mb)]));
        Assert.Null(row.Path);
        Assert.Equal(windows, row.Windows);
    }

    [Fact]
    public void New_process_has_no_cpu_yet()
    {
        var g = Assert.Single(Top([], [new(7, "game", @"D:\g.exe", 9000, Mb)]));
        Assert.Equal(0, g.Cpu);
    }

    [Fact]
    public void Self_and_idle_are_hidden()
    {
        ProcSample[] after = [new(0, "Idle", null, 0, 0), new(4, "System", null, 0, Mb), new(99, "Akuma", @"C:\A\Akuma.exe", 0, Mb)];
        Assert.Empty(Top(after, after));
    }

    [Fact]
    public void Sorted_by_memory_and_cut_to_n()
    {
        var after = Enumerable.Range(1, 20).Select(i => new ProcSample(i, "p" + i, @"C:\P\p.exe", 0, i * Mb)).ToArray();
        var top = ProcessGroups.Top(after, after, 1000, 4, 99, Win, n: 15);
        Assert.Equal(15, top.Count);
        Assert.Equal("p20", top[0].Name);
    }

    [Fact]
    public void Helper_in_vpn_folder_is_protected()
    {
        var g = Assert.Single(Top([], [new(5, "devcon", @"C:\Program Files\AmneziaVPN\devcon.exe", 0, Mb)]));
        Assert.True(g.Protected);
        Assert.Equal("AmneziaVPN (devcon)", g.Title);
    }

    [Fact]
    public void Windows_parts_are_marked()
    {
        var top = Top([], [new(5, "explorer", @"C:\Windows\explorer.exe", 0, 2 * Mb), new(6, "foo", @"C:\Windows\System32\foo.exe", 0, Mb)]);
        Assert.All(top, g => Assert.True(g.Windows));
    }

    [Fact]
    public void Shared_webview_runtime_is_windows()
    {
        var g = Assert.Single(Top([], [new(8, "msedgewebview2", @"C:\Program Files (x86)\Microsoft\EdgeWebView\Application\msedgewebview2.exe", 0, Mb)]));
        Assert.True(g.Windows);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-running.exe")]
    [InlineData(@"D:\other.exe")]
    public void Never_target_by_name_alone(string path) =>
        Assert.Throws<InvalidOperationException>(() => ProcessGroups.Kill("akuma-test-nonexistent", 99, path));

    [Theory]
    [InlineData("msedgewebview2")]
    [InlineData("winws")]
    [InlineData("AmneziaVPN")]
    [InlineData("dwm")]
    [InlineData("explorer")]
    public void Kill_refuses_protected_and_windows(string name) =>
        Assert.Throws<InvalidOperationException>(() => ProcessGroups.Kill(name, 99, $@"C:\Tools\{name}.exe"));
}
