using System.Runtime.InteropServices;

namespace Akuma.Core.Telemetry;

/// <summary>CPU, RAM and disk from Windows performance counters — the same numbers Task Manager shows.</summary>
public sealed class SystemSource : ISystemSource, IDisposable
{
    private readonly PdhQuery _query = new();
    // each counter on its own: one broken counter on a "tweaked" PC costs only its own field
    private readonly PdhCounter? _utility, _processorTime, _performance, _frequency, _diskIdle;

    public SystemSource()
    {
        _utility = _query.TryAdd(@"\Processor Information(_Total)\% Processor Utility");
        _processorTime = _query.TryAdd(@"\Processor(_Total)\% Processor Time");
        _performance = _query.TryAdd(@"\Processor Information(_Total)\% Processor Performance");
        _frequency = _query.TryAdd(@"\Processor Information(_Total)\Processor Frequency");
        _diskIdle = _query.TryAdd(@"\PhysicalDisk(_Total)\% Idle Time");
        _query.Collect(); // prime rate counters so the first real sample already has values
    }

    public SystemReading Read()
    {
        _query.Collect();

        var load = Load(_utility?.Value() ?? _processorTime?.Value());
        var perf = _performance?.Value(allowOver100: true);
        var freq = _frequency?.Value();
        double? clock = perf is { } p && freq is { } f ? p * f / 100 : freq;
        double? disk = _diskIdle?.Value() is { } idle ? Math.Clamp(100 - idle, 0, 100) : null;

        var mem = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        double used = 0, total = 0;
        if (GlobalMemoryStatusEx(ref mem))
        {
            total = mem.TotalPhys / (double)(1L << 30);
            used = (mem.TotalPhys - mem.AvailPhys) / (double)(1L << 30);
        }

        return new SystemReading(Round(load), Round(clock, 0), Math.Round(used, 1), Math.Round(total, 1), Round(disk));
    }

    /// <summary>
    /// «Processor Utility» counts turbo as extra work: a fully busy CPU at 114 % of its base clock reads 114 %, and PDH does not
    /// cap it. Task Manager shows 100 % then, and so does Akuma.
    /// </summary>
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
