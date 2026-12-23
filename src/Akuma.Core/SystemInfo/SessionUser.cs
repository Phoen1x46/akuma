using System.Runtime.InteropServices;

namespace Akuma.Core.SystemInfo;

/// <summary>
/// Who is signed in to this Windows session. On a PC where the player has an ordinary account, the UAC prompt takes the
/// password of an administrator, and Akuma then runs as that administrator: HKCU, the desktop, TEMP and «at sign-in» are theirs.
/// </summary>
public static class SessionUser
{
    /// <summary>The signed-in user when Akuma runs as somebody else; null in the usual case or when Windows does not say.</summary>
    public static string? Other() => Differs(Ask(5 /* WTSUserName */), Ask(7 /* WTSDomainName */), Environment.UserName, Environment.UserDomainName);

    internal static string? Differs(string? user, string? domain, string ownUser, string ownDomain) =>
        string.IsNullOrEmpty(user)
        || user.Equals(ownUser, StringComparison.OrdinalIgnoreCase) && (string.IsNullOrEmpty(domain) || domain.Equals(ownDomain, StringComparison.OrdinalIgnoreCase))
            ? null : user;

    static string? Ask(int what)
    {
        if (!WTSQuerySessionInformationW(IntPtr.Zero, -1 /* this session */, what, out var text, out _)) return null;
        try { return Marshal.PtrToStringUni(text); }
        finally { WTSFreeMemory(text); }
    }

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int info, out IntPtr buffer, out int bytes);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr memory);
}
