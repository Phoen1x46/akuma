using System.Security.AccessControl;
using System.Security.Principal;

namespace Akuma.Core.Drivers;

/// <summary>
/// Where the NVIDIA installer is downloaded: %ProgramData%\Akuma\downloads, writable only by administrators and SYSTEM.
/// Akuma runs the installer with its own (administrator) rights, so an ordinary program must not be able to swap the file,
/// plant files next to it or turn the folder into a link to somewhere else.
/// </summary>
public static class DownloadFolder
{
    public static readonly string Default =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Akuma", "downloads");

    static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, null);

    public static bool TrustedOwner(SecurityIdentifier? owner) => owner is not null && (owner == Admins || owner == System);

    /// <summary>Creates or checks the folder and its parent; refuses links and folders someone else made.</summary>
    public static void Prepare(string dir)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(dir))!;
        foreach (var path in new[] { parent, dir })
        {
            var info = new DirectoryInfo(path);
            if (!info.Exists) info.Create(Locked());
            // checked after creating too: someone may have made the folder in between, and then Create did nothing
            info.Refresh();
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("Папка загрузок подменена ссылкой — загрузка отменена");
            if (!TrustedOwner(info.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier))
                throw new InvalidOperationException($"Папку «{path}» создала не Akuma — удали её и повтори загрузку");
            info.SetAccessControl(Locked());
        }
    }

    /// <summary>
    /// A folder of ours that somebody else made first (anyone may create folders in %ProgramData%) is renamed out of the way:
    /// otherwise an ordinary program could switch the protected folder off for good just by creating it before Akuma does.
    /// </summary>
    public static void SetForeignAside(string dir)
    {
        var info = new DirectoryInfo(dir);
        if (!info.Exists || !Environment.IsPrivilegedProcess) return;
        if (!info.Attributes.HasFlag(FileAttributes.ReparsePoint)
            && TrustedOwner(info.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier)) return;
        Directory.Move(dir, $"{dir}.foreign-{DateTime.Now:yyyyMMdd-HHmmss}");
    }

    static DirectorySecurity Locked()
    {
        var s = new DirectorySecurity();
        s.SetOwner(Admins); // not left to the account's default owner, which may be the user themself
        s.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var who in new[] { Admins, System })
            s.AddAccessRule(new FileSystemAccessRule(who, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        return s;
    }
}
