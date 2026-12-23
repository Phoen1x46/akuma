using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Akuma.Core.Cleaning;

/// <summary>
/// Deletes through an open handle, never by path. Akuma runs elevated while TEMP and the shader caches are writable by the
/// user's ordinary programs: between listing a folder and deleting by path, one could swap a subfolder for a junction and
/// make Akuma delete files elsewhere as administrator. Here the object is opened without following links, its real path is
/// read from the handle and must lie inside the root, and the same handle is then marked for deletion.
/// </summary>
public static class HandleDelete
{
    /// <summary>The real path of a folder root (null if it is missing or itself a link).</summary>
    public static string? FinalPath(string path)
    {
        using var h = Open(path, read: true);
        if (h.IsInvalid || IsLink(h)) return null;
        return Final(h);
    }

    /// <summary>Where a path leads after every link in it, its own last part included; null if it is missing.</summary>
    public static string? RealPath(string path)
    {
        using var h = Open(path, read: true, follow: true);
        return h.IsInvalid ? null : Final(h);
    }

    /// <summary>Whether <paramref name="path"/> really lies inside <paramref name="rootFinal"/> (checked on the object itself).</summary>
    public static bool Inside(string path, string rootFinal)
    {
        using var h = Open(path, read: true);
        return !h.IsInvalid && !IsLink(h) && Under(Final(h), rootFinal);
    }

    /// <param name="rootFinal">real path of the cleaning root; for a single-file root, the file's own real path</param>
    public static bool TryDelete(string path, string rootFinal)
    {
        using var h = Open(path, read: false);
        if (h.IsInvalid || IsLink(h)) return false;
        var final = Final(h);
        if (final is null || !(Under(final, rootFinal) || final.Equals(rootFinal, StringComparison.OrdinalIgnoreCase))) return false;
        // POSIX semantics + ignore read-only (Windows 10 1709+); older systems: the classic flag
        var ex = new DispositionEx { Flags = 0x1 | 0x2 | 0x10 };
        if (SetFileInformationByHandle(h, 21 /* FileDispositionInfoEx */, ref ex, Marshal.SizeOf<DispositionEx>())) return true;
        var classic = new Disposition { DeleteFile = 1 };
        return SetFileInformationByHandle(h, 4 /* FileDispositionInfo */, ref classic, Marshal.SizeOf<Disposition>());
    }

    static SafeFileHandle Open(string path, bool read, bool follow = false) =>
        CreateFileW(@"\\?\" + Path.GetFullPath(path), read ? 0x80u /* FILE_READ_ATTRIBUTES */ : 0x10000u | 0x80u /* DELETE */,
            0x7 /* share all */, IntPtr.Zero, 3 /* OPEN_EXISTING */,
            (follow ? 0u : 0x00200000u /* OPEN_REPARSE_POINT */) | 0x02000000u /* BACKUP_SEMANTICS: folders too */, IntPtr.Zero);

    static bool IsLink(SafeFileHandle h) =>
        !GetFileInformationByHandle(h, out var info) || (info.Attributes & 0x400 /* REPARSE_POINT */) != 0;

    static string? Final(SafeFileHandle h)
    {
        var sb = new StringBuilder(1024);
        int n = GetFinalPathNameByHandleW(h, sb, sb.Capacity, 0);
        if (n <= 0 || n >= sb.Capacity) return null;
        var s = sb.ToString(0, n);
        if (s.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)) return @"\\" + s[8..];
        return s.StartsWith(@"\\?\", StringComparison.Ordinal) ? s[4..] : s;
    }

    static bool Under(string? final, string root) =>
        final is not null && final.Length > root.Length + 1 &&
        final.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    [StructLayout(LayoutKind.Sequential)] struct DispositionEx { public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] struct Disposition { public byte DeleteFile; }
    [StructLayout(LayoutKind.Sequential)]
    struct ByHandleInfo
    {
        public uint Attributes; public long Created, Accessed, Written; public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle h, out ByHandleInfo info);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern int GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder path, int size, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle h, int infoClass, ref DispositionEx info, int size);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle h, int infoClass, ref Disposition info, int size);
}
