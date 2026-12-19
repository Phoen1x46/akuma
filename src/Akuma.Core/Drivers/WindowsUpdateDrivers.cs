using System.Runtime.InteropServices;

namespace Akuma.Core.Drivers;

public sealed record WuInstallResult(int Installed, int Failed, bool Reboot);

/// <summary>Drivers from Windows Update through its own COM API (WUA) — the official source, nothing else.</summary>
public static class WindowsUpdateDrivers
{
    const string Criteria = "IsInstalled=0 and Type='Driver' and IsHidden=0";

    /// <summary>Puts the device each update is for: the first device with that hardware id, else with that compatible id.</summary>
    public static IReadOnlyList<DriverUpdate> Match(IEnumerable<DeviceDriver> devices, IEnumerable<DriverUpdate> updates)
    {
        var list = devices.ToList();
        return updates.Select(u => u with { DeviceId = For(list, u.HardwareId).FirstOrDefault()?.Id }).ToList();
    }

    /// <summary>Devices an update can land on: hardware id matches first, then compatible id matches.</summary>
    static IEnumerable<DeviceDriver> For(IReadOnlyList<DeviceDriver> devices, string? hw) =>
        hw is null ? []
            : devices.Where(d => d.HardwareIds.Contains(hw, StringComparer.OrdinalIgnoreCase))
                .Concat(devices.Where(d => (d.CompatibleIds ?? []).Contains(hw, StringComparer.OrdinalIgnoreCase)));

    /// <summary>
    /// A VPN driver (the user's hard rule): VPN words in its title, maker or provider, or any device it can land on is protected.
    /// </summary>
    public static bool IsProtected(DriverUpdate u, IReadOnlyList<DeviceDriver> devices) =>
        DriverInventory.IsProtectedText(u.Title) || DriverInventory.IsProtectedText(u.Manufacturer) || DriverInventory.IsProtectedText(u.Provider)
        || For(devices, u.HardwareId).Any(DriverInventory.IsProtected);

    /// <summary>Asks Windows Update which drivers it has for this PC (10–60 s, works without administrator rights).</summary>
    public static IReadOnlyList<DriverUpdate> Search()
    {
        var list = new List<DriverUpdate>();
        foreach (dynamic u in Find(Session()).Updates) list.Add(Of(u));
        return list;
    }

    static DriverUpdate Of(dynamic u)
    {
        object? raw = u.DriverVerDate;
        return new((string)u.Identity.UpdateID, (string)u.Title, (string?)u.DriverClass, (string?)u.DriverManufacturer, raw as DateTime?,
            (string?)u.DriverHardwareID, (long)(decimal)u.MaxDownloadSize, null, (string?)u.DriverProvider);
    }

    /// <summary>
    /// Downloads and installs the chosen updates. A driver for a VPN adapter is refused before anything is downloaded.
    /// Needs administrator rights; not undoable by Akuma (Windows keeps the old driver for «Откатить»).
    /// </summary>
    public static WuInstallResult Install(IReadOnlyCollection<string> ids, IReadOnlyList<DeviceDriver> devices, Action<string, int> progress)
    {
        dynamic session = Session();
        var found = new List<dynamic>();
        foreach (dynamic u in Find(session).Updates)
            if (ids.Contains((string)u.Identity.UpdateID)) found.Add(u);
        if (found.Count == 0) throw new InvalidOperationException("Этих обновлений больше нет — проверь заново");

        foreach (var u in found)
            if (IsProtected(Of(u), devices)) throw new InvalidOperationException("Akuma не трогает защищённые программы");

        dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!)!;
        foreach (var u in found)
        {
            if (!(bool)u.EulaAccepted) u.AcceptEula();
            coll.Add(u);
        }
        progress("download", 0);
        dynamic downloader = session.CreateUpdateDownloader();
        downloader.Updates = coll;
        downloader.Download();
        progress("install", 50);
        dynamic installer = session.CreateUpdateInstaller();
        installer.Updates = coll;
        dynamic result = installer.Install();
        int ok = 0;
        for (int i = 0; i < found.Count; i++)
            if ((int)result.GetUpdateResult(i).ResultCode is 2 or 3) ok++; // succeeded, succeeded with errors
        progress("install", 100);
        return new(ok, found.Count - ok, (bool)result.RebootRequired);
    }

    public static string Say(Exception ex) => (uint)ex.HResult switch
    {
        0x80070422 => "Служба Windows Update отключена — включи её, чтобы искать драйверы",
        0x8024402C or 0x80072EE7 or 0x80072EFD or 0x80072EE2 => "Нет связи с сервером Windows Update",
        0x80240044 or 0x80070005 => "Нужны права администратора",
        _ => $"Windows Update не ответил (код 0x{ex.HResult:X8})",
    };

    static dynamic Session()
    {
        dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
        s.ClientApplicationID = "Akuma";
        return s;
    }

    static dynamic Find(dynamic session) => session.CreateUpdateSearcher().Search(Criteria);
}
