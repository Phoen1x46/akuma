using System.Globalization;
using Akuma.Core.Games;

namespace Akuma.Core.Tests;

public class PresentMonCsvTests
{
    // Заголовок PresentMon 2.6.1 с --v2_metrics --no_track_input (PresentMon/CsvOutput.cpp).
    const string Header = "Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,CPUStartTime,FrameTime,CPUBusy,CPUWait,GPULatency,GPUTime,GPUBusy,GPUWait,DisplayLatency,DisplayedTime,AnimationError,AnimationTime,MsFlipDelay";

    static string Row(string chain, string frame, string cpuBusy, string gpuBusy, string displayed) =>
        $"dota2.exe,1234,{chain},DXGI,0,512,1,Hardware: Independent Flip,12.5,{frame},{cpuBusy},0.4,1.1,6.2,{gpuBusy},0.3,9.8,{displayed},0.0,12.4,0.0";

    [Fact]
    public void Parses_v2_row_by_header_names()
    {
        var csv = new PresentMonCsv();
        Assert.True(csv.TryHeader(Header));
        Assert.True(csv.TryParse(Row("0x000001", "6.94", "5.10", "6.20", "6.90"), out var chain, out var f));
        Assert.Equal("0x000001", chain);
        Assert.Equal(new Frame(6.94, 5.10, 6.20, true), f);
    }

    [Fact]
    public void Columns_in_other_order_still_parse()
    {
        var csv = new PresentMonCsv();
        Assert.True(csv.TryHeader("FrameTime,GPUBusy,Application,DisplayedTime,SwapChainAddress,CPUBusy"));
        Assert.True(csv.TryParse("8.5,7.5,game.exe,8.4,0xAB,3.0", out var chain, out var f));
        Assert.Equal("0xAB", chain);
        Assert.Equal(new Frame(8.5, 3.0, 7.5, true), f);
    }

    [Fact]
    public void NA_displayed_means_not_displayed()
    {
        var csv = new PresentMonCsv();
        csv.TryHeader(Header);
        Assert.True(csv.TryParse(Row("0x1", "6.94", "5.10", "6.20", "NA"), out _, out var f));
        Assert.False(f.Displayed);
    }

    [Fact]
    public void Missing_gpu_busy_column_means_zero()
    {
        var csv = new PresentMonCsv();
        csv.TryHeader("SwapChainAddress,FrameTime,CPUBusy,DisplayedTime");
        Assert.True(csv.TryParse("0x1,10,4,9", out _, out var f));
        Assert.Equal(0, f.GpuBusyMs);
    }

    [Fact]
    public void Garbage_and_lines_before_header_are_ignored()
    {
        var csv = new PresentMonCsv();
        Assert.False(csv.TryParse(Row("0x1", "6.94", "5.10", "6.20", "6.90"), out _, out _));
        Assert.False(csv.TryHeader("warning: something"));
        Assert.True(csv.TryHeader(Header));
        Assert.False(csv.TryParse("", out _, out _));
        Assert.False(csv.TryParse("a,b,c", out _, out _));
        Assert.False(csv.TryParse(Row("0x1", "abc", "5.10", "6.20", "6.90"), out _, out _));
    }

    [Fact]
    public void Main_chain_is_the_one_with_most_frames()
    {
        var rows = new List<(string, Frame)>();
        for (int i = 0; i < 300; i++)
        {
            rows.Add(("0x1", new Frame(10 + i % 3, 1, 1, true)));
            if (i % 15 == 0) rows.Add(("0x2", new Frame(100, 1, 1, true)));
        }
        var main = PresentMonCsv.MainChain(rows);
        Assert.Equal(300, main.Count);
        Assert.Equal([10.0, 11.0, 12.0, 10.0], main.Take(4).Select(f => f.FrameMs));
    }

    [Fact]
    public void Russian_locale_does_not_break_numbers()
    {
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
        try
        {
            var csv = new PresentMonCsv();
            csv.TryHeader(Header);
            Assert.True(csv.TryParse(Row("0x1", "16.6", "5.10", "6.20", "6.90"), out _, out var f));
            Assert.Equal(16.6, f.FrameMs);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Fact]
    public void A_comma_in_the_exe_name_does_not_lose_the_frames()
    {
        var csv = new PresentMonCsv();
        Assert.True(csv.TryHeader("Application,ProcessID,SwapChainAddress,FrameTime,CPUBusy,GPUBusy,DisplayedTime"));
        Assert.True(csv.TryParse("One, Two.exe,42,0xA,10.5,3,6,NA", out var chain, out var f));
        Assert.Equal(("0xA", 10.5, 3.0, 6.0, false), (chain, f.FrameMs, f.CpuBusyMs, f.GpuBusyMs, f.Displayed));
        Assert.False(csv.TryParse("Game.exe,42,0xA,10.5", out _, out _));
    }
}
