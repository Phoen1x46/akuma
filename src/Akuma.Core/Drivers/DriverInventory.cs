using System.Management;
using Akuma.Core.Games;

namespace Akuma.Core.Drivers;

/// <summary>Devices and their drivers from WMI (read only).</summary>
public static class DriverInventory
{
    public static IReadOnlyList<DeviceDriver> Read()
    {
        var entities = new Dictionary<string, (string? Name, string? Class, string[] Hw, string[] Compatible, int Problem)>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in Rows("SELECT PNPDeviceID, Name, PNPClass, HardwareID, CompatibleID, ConfigManagerErrorCode FROM Win32_PnPEntity"))
            if (e["PNPDeviceID"] is string id)
                entities[id] = (e["Name"] as string, e["PNPClass"] as string, e["HardwareID"] as string[] ?? [], e["CompatibleID"] as string[] ?? [],
                    Convert.ToInt32(e["ConfigManagerErrorCode"] ?? 0));

        var list = new List<DeviceDriver>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in Rows("SELECT DeviceID, DeviceName, DeviceClass, DriverProviderName, DriverVersion, DriverDate, InfName FROM Win32_PnPSignedDriver"))
        {
            if (d["DeviceID"] is not string id || d["DeviceName"] is not string name || !seen.Add(id)) continue;
            entities.TryGetValue(id, out var e);
            list.Add(new(id, name, d["DeviceClass"] as string ?? e.Class ?? "", d["DriverProviderName"] as string, d["DriverVersion"] as string,
                Date(d["DriverDate"] as string), d["InfName"] as string, e.Hw ?? [], e.Problem, e.Compatible ?? []));
        }
        // a device with a problem may have no driver at all (code 28): it is shown too
        foreach (var (id, e) in entities)
            if (e.Problem != 0 && !seen.Contains(id))
                list.Add(new(id, e.Name ?? id, e.Class ?? "", null, null, null, null, e.Hw, e.Problem, e.Compatible));
        return list;
    }

    /// <summary>
    /// Shown by default: problems, video, network and sound, and anything with a driver that is not Microsoft's own.
    /// Entries with no driver provider at all (Bluetooth profiles and the like) are not.
    /// </summary>
    public static bool Important(DeviceDriver d) =>
        d.Problem != 0
        || d.Class.ToUpperInvariant() is "DISPLAY" or "NET" or "MEDIA"
        || d.Provider is { } p && !p.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);

    static readonly string[] Vpn = ["vpn", "wireguard", "wintun", "tap-windows", "openvpn", "amnezia"];

    /// <summary>A VPN adapter's driver: no buttons, never installed over (the user's hard rule).</summary>
    public static bool IsProtected(DeviceDriver d) => IsProtectedText(d.Name) || IsProtectedText(d.Provider) || IsProtectedText(d.Inf);

    /// <summary>Any VPN word (vpn, wireguard, wintun, tap-windows, openvpn, amnezia) or a protected program's name in the text.</summary>
    public static bool IsProtectedText(string? s) =>
        s is not null && (Vpn.Any(v => s.Contains(v, StringComparison.OrdinalIgnoreCase)) || ProtectedNames.IsProtected(s) || ProtectedNames.IsProtectedCommand(s));

    static DateTime? Date(string? cim)
    {
        try { return cim is null ? null : ManagementDateTimeConverter.ToDateTime(cim); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    static List<Dictionary<string, object?>> Rows(string wql)
    {
        using var searcher = new ManagementObjectSearcher(wql);
        using var results = searcher.Get();
        var rows = new List<Dictionary<string, object?>>();
        foreach (var o in results)
            using (o)
            {
                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in o.Properties) row[p.Name] = p.Value;
                rows.Add(row);
            }
        return rows;
    }
}
