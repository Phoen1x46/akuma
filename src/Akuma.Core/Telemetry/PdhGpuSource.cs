namespace Akuma.Core.Telemetry;

/// <summary>
/// Any GPU (AMD, Intel, NVIDIA without NVML): load and video memory from Windows' own GPU counters.
/// Temperature, clocks and power are not exposed there, so they stay null.
/// </summary>
public sealed class PdhGpuSource : IGpuSource, IDisposable
{
    private readonly string _name;
    private readonly PdhQuery _query = new();
    private readonly PdhCounter? _engines, _dedicated;

    public PdhGpuSource(string name)
    {
        _name = name;
        _engines = _query.TryAdd(@"\GPU Engine(*engtype_3D)\Utilization Percentage"); // absent on old Windows 10
        _dedicated = _query.TryAdd(@"\GPU Adapter Memory(*)\Dedicated Usage");
        _query.Collect();
    }

    public GpuSnapshot? Read()
    {
        if (_engines is null && _dedicated is null) return null;
        _query.Collect();

        return Summarize(_name, _engines?.Instances() ?? [], _dedicated?.Instances() ?? []);
    }

    // Match the busiest 3D engine to its own adapter's memory by LUID and physical index.
    internal static GpuSnapshot? Summarize(string name, IReadOnlyList<(string Instance, double Value)> engines,
        IReadOnlyList<(string Instance, double Value)> memory)
    {
        static string Adapter(string key)
        {
            int end = key.IndexOf("_eng_", StringComparison.OrdinalIgnoreCase);
            return end < 0 ? key : key[..end];
        }
        var comparer = StringComparer.OrdinalIgnoreCase;
        var loads = engines.GroupBy(i => EngineKey(i.Instance), comparer)
            .Select(g => (Id: Adapter(g.Key), Load: g.Sum(i => i.Value)))
            .OrderByDescending(i => i.Load).ToArray();
        var ids = loads.Select(i => i.Id).Concat(memory.Select(i => EngineKey(i.Instance)))
            .Distinct(comparer).ToArray();
        if (ids.Length == 0) return null;
        if (ids.Length > 1 && loads.Length == 0) return null;
        var active = loads.Length > 0 ? loads[0].Id : ids[0];
        var bytes = memory.Where(i => comparer.Equals(EngineKey(i.Instance), active))
            .Select(i => (double?)i.Value).Max();
        // a virtual or idle adapter (Basic Render Driver) does not make a PC multi-GPU: only two adapters really drawing do
        return new GpuSnapshot(loads.Where(l => l.Load >= 1).Select(l => l.Id).Distinct(comparer).Count() > 1 ? "Несколько GPU · самая загруженная 3D-карта" : name,
            loads.Length == 0 ? null : Math.Round(Math.Clamp(loads[0].Load, 0, 100), 1),
            null, null, null, bytes is > 0 ? Math.Round(bytes.Value / (1L << 30), 2) : null, null, null);
    }

    public void Dispose() => _query.Dispose();

    /// <summary>"pid_1234_luid_0x0_0x1_phys_0_eng_0_engtype_3D" → "luid_0x0_0x1_phys_0_eng_0_engtype_3D".</summary>
    internal static string EngineKey(string instance)
    {
        var at = instance.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
        return at < 0 ? instance : instance[at..];
    }
}
