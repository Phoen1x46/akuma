using Akuma.Core.Games;

namespace Akuma.Core.Cleaning;

/// <summary>
/// One kind of junk. A root is a folder (its contents are cleaned, the folder stays) or a single file.
/// Bases: the folders the roots are built from; on the way from its base to a root there must be no link.
/// </summary>
public sealed record CleanTarget(string Id, IReadOnlyList<string> Roots, TimeSpan MinAge, bool NeedsAdmin, IReadOnlyList<string>? Bases = null);

public sealed record CleanSize(long Bytes, int Files);

public sealed record CleanResult(long Freed, int Deleted, int Skipped);

/// <summary>
/// Measures and deletes junk. Never walks into a link or junction (it could lead to the user's documents),
/// never touches a protected program's files, skips what is in use and goes on.
/// </summary>
public static class Cleaner
{
    public static CleanSize Scan(CleanTarget t, DateTime nowUtc)
    {
        long bytes = 0;
        int files = 0;
        Walk(t, nowUtc, (f, _) => { bytes += f.Length; files++; return false; }, clean: false);
        return new(bytes, files);
    }

    public static CleanResult Clean(CleanTarget t, DateTime nowUtc)
    {
        long freed = 0;
        int deleted = 0, skipped = 0;
        Walk(t, nowUtc, (f, rootFinal) =>
        {
            try
            {
                long length = f.Length;
                // by handle, checked to lie inside the root: a swapped-in junction cannot redirect the deletion
                if (!HandleDelete.TryDelete(f.FullName, rootFinal)) { skipped++; return false; }
                freed += length;
                deleted++;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; return false; }
        }, clean: true);
        return new(freed, deleted, skipped);
    }

    static void Walk(CleanTarget t, DateTime nowUtc, Func<FileInfo, string, bool> visit, bool clean)
    {
        var cutoff = nowUtc - t.MinAge;
        foreach (var root in t.Roots)
        {
            if (ProtectedNames.IsProtectedPath(root) || !SafeRoot(root)) continue;
            if (HandleDelete.FinalPath(root) is not { } rootFinal) continue; // missing, or a link
            if (!OnItsPlace(root, rootFinal, t.Bases) || ProtectedNames.IsProtectedPath(rootFinal)) continue;
            if (File.Exists(root))
            {
                var f = new FileInfo(root);
                if (Fits(f, cutoff)) visit(f, rootFinal);
            }
            else if (Directory.Exists(root)) Folder(new DirectoryInfo(root), rootFinal, cutoff, visit, clean);
        }
    }

    /// <summary>
    /// Whether a root really is where its path says: %LOCALAPPDATA%\AMD made a junction would send Akuma, an administrator,
    /// to clean a folder of the same name anywhere on the PC. The base itself may be a link (a profile moved to another drive).
    /// </summary>
    static bool OnItsPlace(string root, string rootFinal, IReadOnlyList<string>? bases)
    {
        foreach (var b in (bases ?? []).Select(b => b.TrimEnd('\\')).Where(b => b.Length > 0))
            if (root.StartsWith(b + "\\", StringComparison.OrdinalIgnoreCase))
                return HandleDelete.RealPath(b) is { } real && rootFinal.Equals(Path.Combine(real, root[(b.Length + 1)..].TrimEnd('\\')), StringComparison.OrdinalIgnoreCase);
        // TEMP is a variable any program can change for the user: it must not lead an administrator into folders only they may write to
        return !AdminFolders.Select(Environment.GetFolderPath).Where(p => p.Length > 0).Select(p => HandleDelete.RealPath(p) ?? p)
            .Any(p => rootFinal.StartsWith(p.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
    }

    static readonly Environment.SpecialFolder[] AdminFolders =
        [Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.Windows, Environment.SpecialFolder.CommonApplicationData];

    static readonly EnumerationOptions Options = new() { IgnoreInaccessible = true, AttributesToSkip = 0, RecurseSubdirectories = false };

    /// <summary>Folders whose whole contents must never be a cleaning root, even if TEMP points there by mistake.</summary>
    public static bool SafeRoot(string root)
    {
        string full;
        try { full = Path.GetFullPath(root).TrimEnd('\\'); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
        if (full.Length <= 2 || Path.GetPathRoot(full)!.TrimEnd('\\').Equals(full, StringComparison.OrdinalIgnoreCase)) return false;
        Environment.SpecialFolder[] precious =
        [
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Windows, Environment.SpecialFolder.System,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.Desktop,
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic,
            Environment.SpecialFolder.MyVideos,
        ];
        if (precious.Select(Environment.GetFolderPath).Any(p => p.Length > 0 && p.TrimEnd('\\').Equals(full, StringComparison.OrdinalIgnoreCase)))
            return false;
        // the root itself being a link or junction could lead anywhere
        try { return !File.GetAttributes(full).HasFlag(FileAttributes.ReparsePoint); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; } // missing: nothing to do anyway
    }

    /// <returns>Whether a file was deleted somewhere inside.</returns>
    static bool Folder(DirectoryInfo dir, string rootFinal, DateTime cutoff, Func<FileInfo, string, bool> visit, bool clean)
    {
        IEnumerable<FileSystemInfo> entries;
        try { entries = dir.EnumerateFileSystemInfos("*", Options).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        bool deleted = false;

        foreach (var e in entries)
        {
            // a link or junction may lead anywhere: it is neither entered nor deleted
            if (e.Attributes.HasFlag(FileAttributes.ReparsePoint) || ProtectedNames.IsProtected(e.Name)) continue;
            if (e is DirectoryInfo sub)
            {
                if (!HandleDelete.Inside(sub.FullName, rootFinal)) continue; // swapped for a link since the listing
                bool inside = Folder(sub, rootFinal, cutoff, visit, clean);
                deleted |= inside;
                // a folder a program has just made for its work stays; one this cleaning emptied, or an old one, goes
                if (clean && (inside || sub.CreationTimeUtc <= cutoff)) TryRemoveEmpty(sub, rootFinal);
            }
            else if (e is FileInfo f && Fits(f, cutoff)) deleted |= visit(f, rootFinal);
        }
        return deleted;
    }

    // both dates: installers unpack files keeping their original, often years-old, write time
    static bool Fits(FileInfo f, DateTime cutoff) =>
        !f.Attributes.HasFlag(FileAttributes.ReparsePoint) && f.LastWriteTimeUtc <= cutoff && f.CreationTimeUtc <= cutoff;

    static void TryRemoveEmpty(DirectoryInfo dir, string rootFinal)
    {
        try { if (!dir.EnumerateFileSystemInfos().Any()) HandleDelete.TryDelete(dir.FullName, rootFinal); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
