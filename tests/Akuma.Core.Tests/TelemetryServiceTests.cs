using Akuma.Core.Telemetry;

namespace Akuma.Core.Tests;

public class TelemetryServiceTests
{
    private sealed class FakeSystem : ISystemSource
    {
        public SystemReading Read() => new(42, 4500, 7.5, 16, 3);
    }

    private sealed class FakeGpu(string? name, bool throws = false) : IGpuSource
    {
        public int Calls { get; private set; }

        public GpuSnapshot? Read()
        {
            Calls++;
            if (throws) throw new InvalidOperationException("driver gone");
            return name is null ? null : new GpuSnapshot(name, 50, 60, 1800, 200, 3, 8, []);
        }
    }

    [Fact]
    public void Disk_activity_is_that_of_the_busiest_disk() =>
        Assert.Equal(92.7, SystemSource.Busiest([("0 D:", 7.3), ("1 C:", 93.4), ("_Total", 50.4)])!.Value, 1);

    [Fact]
    public void No_disk_counter_is_no_data() => Assert.Null(SystemSource.Busiest([]));

    [Fact]
    public void One_gpu_with_two_busy_3d_engines_keeps_its_name()
    {
        const string a = "luid_0x0_0x1_phys_0";
        var s = PdhGpuSource.Summarize("Radeon", [("pid_1_" + a + "_eng_0_engtype_3D", 40), ("pid_1_" + a + "_eng_1_engtype_3D", 5)], [(a, 1L << 30)]);
        Assert.Equal("Radeon", s!.Name);
    }

    [Theory]
    [InlineData("Player", "PC", "Parent", "PC", "Player")]   // an administrator's password typed at the UAC prompt
    [InlineData("Player", "PC", "player", "pc", null)]
    [InlineData("Player", "", "Player", "PC", null)]
    [InlineData(null, null, "Player", "PC", null)]           // Windows did not say
    [InlineData("Admin", "WORK", "Admin", "PC", "Admin")]    // same name, another account
    public void Other_signed_in_user(string? user, string? domain, string own, string ownDomain, string? expected) =>
        Assert.Equal(expected, Akuma.Core.SystemInfo.SessionUser.Differs(user, domain, own, ownDomain));

    [Theory]
    [InlineData(111.4, 100.0)]
    [InlineData(63.2, 63.2)]
    [InlineData(null, null)]
    public void Cpu_load_never_goes_over_100(double? counter, double? shown) => Assert.Equal(shown, SystemSource.Load(counter));

    [Fact]
    public void Uses_fallback_when_primary_returns_null()
    {
        var s = new TelemetryService(new FakeSystem(), new FakeGpu(null), new FakeGpu("fallback")).Sample();
        Assert.Equal("fallback", s.Gpu?.Name);
    }

    [Fact]
    public void Uses_fallback_when_primary_throws()
    {
        var s = new TelemetryService(new FakeSystem(), new FakeGpu("primary", throws: true), new FakeGpu("fallback")).Sample();
        Assert.Equal("fallback", s.Gpu?.Name);
    }

    [Fact]
    public void Gpu_null_when_both_sources_throw()
    {
        var s = new TelemetryService(new FakeSystem(), new FakeGpu("a", throws: true), new FakeGpu("b", throws: true)).Sample();
        Assert.Null(s.Gpu);
        Assert.Equal(42, s.CpuLoadPct);
        Assert.Equal(7.5, s.RamUsedGb);
        Assert.Equal(16, s.RamTotalGb);
    }

    private sealed class BrokenSystem : ISystemSource
    {
        public SystemReading Read() => throw new InvalidOperationException("counters gone");
    }

    [Fact]
    public void Broken_system_counters_do_not_kill_the_sample()
    {
        var s = new TelemetryService(new BrokenSystem(), new FakeGpu("primary"), new FakeGpu("fallback")).Sample();
        Assert.Null(s.CpuLoadPct);
        Assert.Null(s.DiskActivePct);
        Assert.Equal("primary", s.Gpu?.Name);
    }

    [Fact]
    public void Missing_counter_is_null_not_an_exception()
    {
        using var q = new PdhQuery();
        Assert.Null(q.TryAdd(@"\No Such Object(_Total)\No Such Counter"));
        Assert.NotNull(q.TryAdd(@"\Processor Information(_Total)\% Processor Utility"));
    }

    [Fact]
    public void Primary_used_when_available()
    {
        var fallback = new FakeGpu("fallback");
        var s = new TelemetryService(new FakeSystem(), new FakeGpu("primary"), fallback).Sample();
        Assert.Equal("primary", s.Gpu?.Name);
        Assert.Equal(0, fallback.Calls);
    }
}
