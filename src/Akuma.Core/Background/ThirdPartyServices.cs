using System.ServiceProcess;
using Akuma.Core.Games;
using Akuma.Core.Tweaks;
using Microsoft.Win32;

namespace Akuma.Core.Background;

public sealed record ServiceEntry(string Name, string Title, string? Description, string ImagePath, StartMode Mode, string? Publisher = null);

/// <summary>
/// Services of other programs (updaters, launchers, vendor helpers) that start with Windows.
/// «Запускать вручную» is a one-action tweak: start mode Manual, back to the saved mode through the journal.
/// Windows' own services are the «Оптимизация» tab's business and are not listed here.
/// </summary>
public static class ThirdPartyServices
{
    public static bool IsThirdParty(string imagePath, string windowsDir)
    {
        var exe = CommandLine.ExePath(imagePath);
        if (exe is null) return false; // drivers and odd entries: leave them alone
        if (Path.GetFileName(exe).Equals("svchost.exe", StringComparison.OrdinalIgnoreCase)) return false;
        // «system32\x.exe» and «\SystemRoot\…» are how Windows writes its own paths
        if (!Path.IsPathFullyQualified(exe) || exe.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) return false;
        var dir = windowsDir.TrimEnd('\\') + "\\";
        return !exe.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
    }

    // Microsoft's own services outside the Windows folder (Defender in ProgramData, WSL, Xbox) are Windows too
    public static bool Shown(ServiceEntry e, bool inJournal, string windowsDir) =>
        IsThirdParty(e.ImagePath, windowsDir) && !IsMicrosoft(e.Publisher)
        && (inJournal || e.Mode is StartMode.Automatic or StartMode.AutomaticDelayed);

    public static bool IsMicrosoft(string? publisher) => publisher?.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) == true;

    public static bool IsProtected(ServiceEntry e) =>
        ProtectedNames.IsProtectedService(e.Name) || ProtectedNames.IsProtectedCommand(e.ImagePath)
        || Words(e.Title).Any(ProtectedNames.IsProtected); // «Мой VPN» run through nssm.exe: only the title tells

    static IEnumerable<string> Words(string title) => title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Prepend(title);

    public static Tweak ToTweak(ServiceEntry e) =>
        new("service:" + e.Name, TweakCategory.Services, Risk.Low, false, WinVer.Both, Restart.Reboot, e.Title, "", "", null,
            [new ServiceAction(e.Name, StartMode.Manual, StartMode.Automatic, e.ImagePath)]);

    /// <summary>All own-process and shared-process services (not drivers) from the registry; unreadable ones are skipped.</summary>
    public static IReadOnlyList<ServiceEntry> Read()
    {
        var list = new List<ServiceEntry>();
        using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
        if (root is null) return list;
        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var name in root.GetSubKeyNames())
        {
            try
            {
                using var key = root.OpenSubKey(name);
                if (key is null || key.GetValue("Type") is not int type || (type & 0x30) == 0) continue;
                if (key.GetValue("ImagePath") is not string image || WindowsSystemState.ModeOf(key) is not { } mode) continue;
                list.Add(new(name, Text(key, "DisplayName") ?? DisplayName(name) ?? name, Text(key, "Description"), image, mode,
                    IsThirdParty(image, windowsDir) ? Publisher(CommandLine.ExePath(image)) : null)); // the file is read only when needed
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        return list;
    }

    // «@%SystemRoot%\…dll,-101» is a resource reference, not text
    static string? Text(RegistryKey key, string name) => key.GetValue(name) is string s && s.Length > 0 && !s.StartsWith('@') ? s : null;

    static string? Publisher(string? exe)
    {
        try { return exe is not null && File.Exists(exe) ? System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).CompanyName : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    static string? DisplayName(string name)
    {
        try { using var sc = new ServiceController(name); return sc.DisplayName; }
        catch (InvalidOperationException) { return null; }
    }
}
