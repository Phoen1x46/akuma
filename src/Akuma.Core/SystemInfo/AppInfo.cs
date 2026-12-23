using System.Management;
using System.Reflection;
using Microsoft.Win32;

namespace Akuma.Core.SystemInfo;

public sealed record AppInfo(string Version, string Os, string Cpu, string Gpu, double RamGb);

public static class SystemInfoReader
{
    public const string NoData = "нет данных";

    private static readonly object Sync = new();
    private static AppInfo? _cached;

    /// <summary>
    /// Hardware does not change while Akuma runs, so WMI is asked once — unless it could not answer: right after sign-in,
    /// when Akuma starts with Windows, WMI may not be ready, and «нет данных» would stay until the next start.
    /// </summary>
    public static AppInfo Read()
    {
        lock (Sync)
        {
            if (_cached is { } c && c.Cpu != NoData && c.Gpu != NoData && c.Os != NoData && c.RamGb > 0) return c;
            return _cached = ReadUncached();
        }
    }

    public static bool IsPhysicalCandidate(string name)
    {
        string[] fake = ["Virtual", "Basic Display", "Basic Render", "Remote Display", "Базовый видеоадаптер", "Удалённый видеоадаптер"];
        return !string.IsNullOrWhiteSpace(name) && !fake.Any(f => name.Contains(f, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Preferred display adapter for the hardware summary, not a per-process GPU binding.</summary>
    public static string PickGpu(IEnumerable<(string Name, ulong Memory)> adapters)
    {
        var best = adapters
            .Where(a => IsPhysicalCandidate(a.Name))
            .OrderByDescending(a => a.Memory)
            .FirstOrDefault();
        return string.IsNullOrWhiteSpace(best.Name) ? NoData : best.Name.Trim();
    }

    public static string FormatOs(string? caption, string? build)
    {
        var name = (caption ?? "").Trim();
        foreach (var vendor in new[] { "Microsoft ", "Майкрософт " }) // localized Windows translates the vendor
            if (name.StartsWith(vendor, StringComparison.OrdinalIgnoreCase)) name = name[vendor.Length..];
        if (name.Length == 0) return NoData;
        return string.IsNullOrWhiteSpace(build) ? name : $"{name} ({build.Trim()})";
    }

    private static AppInfo ReadUncached()
    {
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";

        var os = Try(() =>
        {
            var o = Query("SELECT Caption, BuildNumber FROM Win32_OperatingSystem").FirstOrDefault();
            return FormatOs(o?["Caption"] as string, o?["BuildNumber"] as string);
        }, NoData);

        var cpu = Try(() =>
        {
            var name = (Query("SELECT Name FROM Win32_Processor").FirstOrDefault()?["Name"] as string)?.Trim();
            return string.IsNullOrEmpty(name) ? NoData : name;
        }, NoData);

        var gpu = Try(() => PickGpu(Query("SELECT Name, AdapterRAM FROM Win32_VideoController")
            .Select(v =>
            {
                var name = (v["Name"] as string ?? "").Trim();
                return (name, VideoMemory(name, v["AdapterRAM"]));
            })), NoData);

        var ram = Try(() => Math.Round(
            Query("SELECT Capacity FROM Win32_PhysicalMemory").Sum(m => Convert.ToDouble(m["Capacity"] ?? 0)) / (1L << 30), 1), 0d);

        return new AppInfo(version, os, cpu, gpu, ram);
    }

    /// <summary>
    /// WMI AdapterRAM is 32-bit and tops out at 4 GB, so the driver's own 64-bit size from the registry is preferred.
    /// </summary>
    private static ulong VideoMemory(string name, object? adapterRam)
    {
        ulong wmi = adapterRam is null ? 0 : Convert.ToUInt64(adapterRam);
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls is null) return wmi;
            foreach (var sub in cls.GetSubKeyNames().Where(s => s.All(char.IsAsciiDigit)))
            {
                using var key = cls.OpenSubKey(sub);
                if (!string.Equals(key?.GetValue("DriverDesc") as string, name, StringComparison.OrdinalIgnoreCase)) continue;
                ulong reg = key!.GetValue("HardwareInformation.qwMemorySize") switch
                {
                    long q => (ulong)q,
                    byte[] b when b.Length >= 8 => BitConverter.ToUInt64(b),
                    _ => key.GetValue("HardwareInformation.MemorySize") switch
                    {
                        int i => (uint)i,
                        byte[] b when b.Length >= 4 => BitConverter.ToUInt32(b),
                        _ => 0UL,
                    },
                };
                return Math.Max(wmi, reg);
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return wmi;
    }

    private static List<Dictionary<string, object?>> Query(string wql)
    {
        using var searcher = new ManagementObjectSearcher(wql);
        using var results = searcher.Get();
        var rows = new List<Dictionary<string, object?>>();
        foreach (var o in results)
        {
            using (o)
            {
                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in o.Properties) row[p.Name] = p.Value;
                rows.Add(row);
            }
        }
        return rows;
    }

    private static T Try<T>(Func<T> read, T fallback)
    {
        try { return read(); }
        catch { return fallback; } // WMI can be broken on a friend's PC; one field must not take the whole page down
    }
}
