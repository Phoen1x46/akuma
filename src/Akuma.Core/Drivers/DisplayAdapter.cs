using Akuma.Core.SystemInfo;

namespace Akuma.Core.Drivers;

public static class DisplayAdapter
{
    public static DeviceDriver? Select(IEnumerable<DeviceDriver> devices, string preferred) =>
        devices.Where(d => d.Class.Equals("DISPLAY", StringComparison.OrdinalIgnoreCase)
            && SystemInfoReader.IsPhysicalCandidate(d.Name) && d.Problem is not (22 or 45))
        .OrderByDescending(d => d.Problem == 0)
        .ThenByDescending(d => d.Name.Equals(preferred, StringComparison.OrdinalIgnoreCase))
        .ThenByDescending(d => Vendor(d) != "other")
        .FirstOrDefault();

    public static string Vendor(DeviceDriver d)
    {
        foreach (var id in d.HardwareIds.Prepend(d.Id))
        {
            if (id.StartsWith(@"PCI\VEN_10DE", StringComparison.OrdinalIgnoreCase)) return "nvidia";
            if (id.StartsWith(@"PCI\VEN_1002", StringComparison.OrdinalIgnoreCase)) return "amd";
            if (id.StartsWith(@"PCI\VEN_8086", StringComparison.OrdinalIgnoreCase)) return "intel";
        }
        var name = d.Name.ToUpperInvariant();
        if (name.Contains("NVIDIA")) return "nvidia";
        if (name.Contains("RADEON") || name.Contains("AMD")) return "amd";
        return name.Contains("INTEL") ? "intel" : "other";
    }
}
