using System.Management;

namespace Akuma.Core.Tweaks;

public enum RestorePointResult { Created, Recent, Disabled, Failed }

/// <summary>Windows restore points through WMI (root\default:SystemRestore). Needs administrator rights.</summary>
public static class RestorePoints
{
    const uint ServiceDisabled = 1058;
    const int ModifySettings = 12, BeginSystemChange = 100;

    /// <summary>
    /// Creates a restore point. Windows makes at most one a day: if none was created but one from the last 24 h exists,
    /// that one is good enough (Recent). WMI errors (no rights, broken repository) are thrown for the caller to log.
    /// </summary>
    public static RestorePointResult Create(string description)
    {
        var before = Newest();
        using var cls = new ManagementClass(new ManagementScope(@"\\.\root\default"), new ManagementPath("SystemRestore"), null);
        using var args = cls.GetMethodParameters("CreateRestorePoint");
        args["Description"] = description;
        args["RestorePointType"] = ModifySettings;
        args["EventType"] = BeginSystemChange;
        using var result = cls.InvokeMethod("CreateRestorePoint", args, null);
        uint code = Convert.ToUInt32(result["ReturnValue"]);

        var after = Newest();
        if (after is { } a && (before is null || a.Sequence > before.Value.Sequence)) return RestorePointResult.Created;
        if (code == ServiceDisabled || after is null) return RestorePointResult.Disabled;
        if (code == 0 && DateTime.Now - after.Value.Created < TimeSpan.FromHours(24)) return RestorePointResult.Recent;
        return RestorePointResult.Failed;
    }

    static (uint Sequence, DateTime Created)? Newest()
    {
        using var searcher = new ManagementObjectSearcher(@"root\default", "SELECT SequenceNumber, CreationTime FROM SystemRestore");
        (uint, DateTime)? newest = null;
        foreach (ManagementObject p in searcher.Get())
            using (p)
            {
                uint seq = Convert.ToUInt32(p["SequenceNumber"]);
                if (newest is null || seq > newest.Value.Item1)
                    newest = (seq, ManagementDateTimeConverter.ToDateTime((string)p["CreationTime"]));
            }
        return newest;
    }
}
