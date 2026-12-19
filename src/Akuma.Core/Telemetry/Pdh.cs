using System.Runtime.InteropServices;

namespace Akuma.Core.Telemetry;

/// <summary>
/// Thin wrapper over pdh.dll. Counters are always added by their English path, so the code works on Russian
/// (and any other) Windows where counter names are localized.
/// </summary>
public sealed class PdhQuery : IDisposable
{
    private IntPtr _query;

    public PdhQuery()
    {
        Check(PdhOpenQueryW(null, IntPtr.Zero, out _query), "PdhOpenQuery");
    }

    public PdhCounter Add(string englishPath)
    {
        Check(PdhAddEnglishCounterW(_query, englishPath, IntPtr.Zero, out var counter), englishPath);
        return new PdhCounter(counter);
    }

    /// <summary>Like <see cref="Add"/>, but a counter missing on this PC (disabled, broken, old Windows) gives null.</summary>
    public PdhCounter? TryAdd(string englishPath) =>
        PdhAddEnglishCounterW(_query, englishPath, IntPtr.Zero, out var counter) == 0 ? new PdhCounter(counter) : null;

    /// <summary>Rate counters (percentages) need two collections before they have a value.</summary>
    public void Collect() => PdhCollectQueryData(_query);

    public void Dispose()
    {
        if (_query == IntPtr.Zero) return;
        PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }

    private static void Check(uint status, string what)
    {
        if (status != 0) throw new InvalidOperationException($"PDH {what}: 0x{status:X8}");
    }

    internal const uint FmtDouble = 0x200, FmtNoCap100 = 0x8000;
    internal const uint MoreData = 0x800007D2;

    [StructLayout(LayoutKind.Explicit)]
    internal struct FmtValue
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public double Double;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FmtItem
    {
        public IntPtr Name;
        public FmtValue Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
    [DllImport("pdh.dll")] internal static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out FmtValue value);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] internal static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bytes, out uint count, IntPtr buffer);
}

public sealed class PdhCounter
{
    private readonly IntPtr _handle;

    internal PdhCounter(IntPtr handle) => _handle = handle;

    /// <summary>Current value, or null while the counter has no valid data yet.</summary>
    public double? Value(bool allowOver100 = false)
    {
        var fmt = PdhQuery.FmtDouble | (allowOver100 ? PdhQuery.FmtNoCap100 : 0);
        if (PdhQuery.PdhGetFormattedCounterValue(_handle, fmt, out _, out var v) != 0 || v.CStatus > 1) return null;
        return v.Double;
    }

    /// <summary>All instances of a wildcard counter, e.g. every GPU engine of every process.</summary>
    public IReadOnlyList<(string Instance, double Value)> Instances()
    {
        uint bytes = 0;
        var status = PdhQuery.PdhGetFormattedCounterArrayW(_handle, PdhQuery.FmtDouble | PdhQuery.FmtNoCap100, ref bytes, out _, IntPtr.Zero);
        if (status != PdhQuery.MoreData || bytes == 0) return [];

        var buffer = Marshal.AllocHGlobal((int)bytes);
        try
        {
            if (PdhQuery.PdhGetFormattedCounterArrayW(_handle, PdhQuery.FmtDouble | PdhQuery.FmtNoCap100, ref bytes, out var count, buffer) != 0) return [];
            var size = Marshal.SizeOf<PdhQuery.FmtItem>();
            var list = new List<(string, double)>((int)count);
            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<PdhQuery.FmtItem>(buffer + i * size);
                if (item.Value.CStatus > 1) continue;
                list.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value.Double));
            }
            return list;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
