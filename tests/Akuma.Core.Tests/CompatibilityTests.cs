using Akuma.Core.Drivers;
using Akuma.Core.Telemetry;

namespace Akuma.Core.Tests;

public class CompatibilityTests
{
    [Fact]
    public void RealMemoryCounters()
    {
        if (Environment.GetEnvironmentVariable("AKUMA_HW") != "1") return;
        Assert.True(Akuma.Core.Background.ProcessGroups.PrivateMemory().GetValueOrDefault(Environment.ProcessId) > 0);
    }

    static DeviceDriver Gpu(string name, string code, int problem = 0) =>
        new(@"PCI\VEN_" + code, name, "DISPLAY", null, null, null, null, [], problem);

    [Theory]
    [InlineData("AMD Radeon RX 7800 XT", "1002", "amd")]
    [InlineData("Intel Arc A770", "8086", "intel")]
    [InlineData("NVIDIA GeForce RTX 3070 Ti", "10DE", "nvidia")]
    public void PreferredAdapterWins(string name, string code, string vendor)
    {
        var target = Gpu(name, code);
        var selected = DisplayAdapter.Select([Gpu("Meta Virtual Monitor", "0000"),
            Gpu("NVIDIA GPU", "10DE"), Gpu("Intel UHD", "8086"), target], name);
        Assert.Same(target, selected);
        Assert.Equal(vendor, DisplayAdapter.Vendor(target));
        Assert.Equal(vendor == "nvidia", NvmlGpuSource.ForAdapter(name) is not null);
    }

    [Fact]
    public void NoUsableDisplay() =>
        Assert.Null(DisplayAdapter.Select([Gpu("Базовый видеоадаптер Майкрософт", "0000"),
            Gpu("NVIDIA", "10DE", 22), Gpu("Intel", "8086", 45)], "NVIDIA"));

    [Fact]
    public void MemoryIsFromSameGpuAsLoad()
    {
        const string a = "luid_0x0_0x1_phys_0", b = "luid_0x0_0x2_phys_0";
        var s = PdhGpuSource.Summarize("GPU", [("pid_1_" + a + "_eng_0_engtype_3D", 21),
            ("pid_2_" + b + "_eng_1_engtype_3D", 35), ("pid_3_" + b + "_eng_1_engtype_3D", 32)],
            [(a, 4L << 30), (b, 1L << 30)]);
        Assert.Equal(67, s!.LoadPct);
        Assert.Equal(1, s.VramUsedGb);
        Assert.Contains("Несколько GPU", s.Name);
    }

    [Fact]
    public void MissingCountersDoNotImplyZeroLoad()
    {
        Assert.Null(PdhGpuSource.Summarize("Intel", [], []));
        Assert.Null(PdhGpuSource.Summarize("AMD", [], [("luid_1", 1L << 30)])!.LoadPct);
    }
}
