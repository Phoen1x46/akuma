using Akuma.Core.Telemetry;
using Xunit.Abstractions;

namespace Akuma.Core.Tests;

public class HardwareSmokeTests(ITestOutputHelper output)
{
    [Fact]
    public void EngineKey_drops_process_id()
    {
        Assert.Equal("luid_0x0_0x1_phys_0_eng_0_engtype_3D", PdhGpuSource.EngineKey("pid_1234_luid_0x0_0x1_phys_0_eng_0_engtype_3D"));
    }

    /// <summary>Reads the real machine. Runs only with AKUMA_HW=1 (needs real counters and, ideally, an NVIDIA GPU).</summary>
    [Fact]
    public void Real_sources_produce_values()
    {
        if (Environment.GetEnvironmentVariable("AKUMA_HW") != "1") return;

        using var sys = new SystemSource();
        using var pdhGpu = new PdhGpuSource("pdh");
        var service = new TelemetryService(sys, new NvmlGpuSource(), pdhGpu);
        TelemetrySnapshot? last = null;
        for (var i = 0; i < 5; i++)
        {
            Thread.Sleep(1000);
            last = service.Sample();
            output.WriteLine(System.Text.Json.JsonSerializer.Serialize(last));
            output.WriteLine("pdh gpu: " + System.Text.Json.JsonSerializer.Serialize(pdhGpu.Read()));
        }

        Assert.NotNull(last!.CpuLoadPct);
        Assert.NotNull(last.CpuClockMhz);
        Assert.True(last.RamTotalGb > 1);
        Assert.NotNull(last.Gpu);
    }

    /// <summary>Reads the real foreground window twice (GPU % needs two samples). Runs only with AKUMA_HW=1.</summary>
    [Fact]
    public void Real_foreground_probe()
    {
        if (Environment.GetEnvironmentVariable("AKUMA_HW") != "1") return;

        using var probe = new Akuma.Core.Games.WindowsProbe();
        var first = probe.Foreground();
        Thread.Sleep(1000);
        var w = probe.Foreground();
        output.WriteLine(System.Text.Json.JsonSerializer.Serialize(first));
        output.WriteLine(System.Text.Json.JsonSerializer.Serialize(w));
        output.WriteLine("name: " + Akuma.Core.Games.WindowsProbe.Name(w!.Exe, w.Path));
        Assert.True(w.Pid > 0);
        Assert.NotEmpty(w.Exe);
    }
}
