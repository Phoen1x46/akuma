namespace Akuma.Core.Telemetry;

/// <summary>LimitReasons: null — unknown (no vendor data), empty — nothing limits the GPU right now.</summary>
public sealed record GpuSnapshot(
    string Name, double? LoadPct, double? TempC, double? CoreClockMhz, double? PowerW,
    double? VramUsedGb, double? VramTotalGb, IReadOnlyList<string>? LimitReasons, double? FanPct = null);

public sealed record TelemetrySnapshot(
    DateTimeOffset At, double? CpuLoadPct, double? CpuClockMhz, double RamUsedGb, double RamTotalGb,
    double? DiskActivePct, GpuSnapshot? Gpu);

public readonly record struct SystemReading(
    double? CpuLoadPct, double? CpuClockMhz, double RamUsedGb, double RamTotalGb, double? DiskActivePct);

public interface IGpuSource { GpuSnapshot? Read(); }

public interface ISystemSource { SystemReading Read(); }

/// <summary>
/// One sample of the whole machine. The GPU comes from the vendor API when there is one, otherwise from Windows counters.
/// A null source (it failed to start on this PC) simply gives «нет данных» for its fields.
/// </summary>
public sealed class TelemetryService(ISystemSource? sys, IGpuSource? primary, IGpuSource? fallback)
{
    public TelemetrySnapshot Sample()
    {
        SystemReading s;
        try { s = sys?.Read() ?? default; }
        catch { s = default; } // broken counters: those fields read «нет данных», the GPU still shows
        return new TelemetrySnapshot(DateTimeOffset.Now, s.CpuLoadPct, s.CpuClockMhz, s.RamUsedGb, s.RamTotalGb, s.DiskActivePct, ReadGpu());
    }

    private GpuSnapshot? ReadGpu()
    {
        try
        {
            var gpu = primary?.Read();
            if (gpu is not null) return gpu;
        }
        catch { /* vendor driver missing or crashed: fall back */ }

        try { return fallback?.Read(); }
        catch { return null; }
    }
}
