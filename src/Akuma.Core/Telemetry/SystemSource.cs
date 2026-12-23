using System.Runtime.InteropServices;

namespace Akuma.Core.Telemetry;

/// <summary>CPU, RAM and disk from Windows performance counters.</summary>
public sealed class SystemSource : ISystemSource, IDisposable
{
    private readonly PdhQuery _query = new();
    // each counter on its own: one broken counter on a "tweaked" PC costs only its own field
    private readonly PdhCounter? _processorTime, _utility, _performance, _frequency, _diskIdle;

    public SystemSource()
    {
        // the share of time the CPU was busy. «% Processor Utility» multiplies it by the turbo clock: 77 % busy reads as 100 %
        _processorTime = _query.TryAdd(@"\Processor Information(_Total)\% Processor Time");
        _utility = _processorTime is null ? _query.TryAdd(@"\Processor Information(_Total)\% Processor Utility") : null;
        _performance = _query.TryAdd(@"\Processor Information(_Total)\% Processor Performance");
        _frequency = _query.TryAdd(@"\Processor Information(_Total)\Processor Frequency");
        _diskIdle = _query.TryAdd(@"\PhysicalDisk(*)\% Idle Time");
        _query.Collect(); // prime rate counters so the first real sample already has values
    }

    public SystemReading Read()
    {
        _query.Collect();

        var load = Load(_processorTime?.Value() ?? _utility?.Value());
        var perf = _performance?.Value(allowOver100: true);
        var freq = _frequency?.Value();
        double? clock = perf is { } p && freq is { } f ? p * f / 100 : freq;
        double? disk = Busiest(_diskIdle?.Instances() ?? []);

        var mem = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        double used = 0, total = 0;
        if (GlobalMemoryStatusEx(ref mem))
        {
            total = mem.TotalPhys / (double)(1L << 30);
            used = (mem.TotalPhys - mem.AvailPhys) / (double)(1L << 30);
        }

        return new SystemReading(Round(load), Round(clock, 0), Math.Round(used, 1), Math.Round(total, 1), Round(disk));
    }

    /// <summary>The busiest disk: the average («_Total») shows 50 % when the game's disk is choking and the other one is idle.</summary>
    internal static double? Busiest(IReadOnlyList<(string Instance, double Value)> idle) => idle
        .Where(d => d.Instance != "_Total").Select(d => (double?)Math.Clamp(100 - d.Value, 0, 100)).Max();

    /// <summary>PDH does not cap percentages, and «Processor Utility» goes over 100 with turbo.</summary>
    internal static double? Load(double? pct) => pct is { } p ? Math.Clamp(p, 0, 100) : null;

    public void Dispose() => _query.Dispose();

    private static double? Round(double? v, int digits = 1) => v is { } x ? Math.Round(x, digits) : null;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);
}
