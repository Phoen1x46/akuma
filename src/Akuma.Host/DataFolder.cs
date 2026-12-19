using System.Security.Principal;
using Akuma.Core.Drivers;

namespace Akuma.Host;

/// <summary>
/// Where Akuma keeps its state: %ProgramData%\Akuma\users\&lt;SID&gt;, writable only by administrators and SYSTEM.
/// Akuma runs elevated, so its journals, ritual list, NVIDIA backups and WebView2 profile must not sit where the user's
/// ordinary programs could rewrite them (0.9.x used %LOCALAPPDATA%\Akuma; its files are copied over once).
/// </summary>
internal static class DataFolder
{
    public static readonly string Old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Akuma");
    public static readonly string Shared = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Akuma");
    public static readonly string Root = Init();
    /// <summary>Why the protected folder could not be used (then Akuma falls back to the old folder); null when all is well.</summary>
    public static string? Problem { get; private set; }

    static string Init()
    {
        try
        {
            var users = Path.Combine(Shared, "users");
            DownloadFolder.Prepare(users);
            var dir = Path.Combine(users, WindowsIdentity.GetCurrent().User!.Value);
            DownloadFolder.Prepare(dir);
            Migrate(dir);
            return dir;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or SystemException)
        {
            Problem = ex.Message;
            return Old;
        }
    }

    static void Migrate(string dir)
    {
        var mark = Path.Combine(dir, ".migrated");
        if (File.Exists(mark)) return;
        if (Directory.Exists(Old) && !new DirectoryInfo(Old).Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            foreach (var name in new[] { "journal.json", "ritual.json", "seals.json", "nvidia-journal.json", "widget.json" })
                Copy(Path.Combine(Old, name), Path.Combine(dir, name));
            foreach (var sub in new[] { "sessions", "backups" })
            {
                var from = new DirectoryInfo(Path.Combine(Old, sub));
                if (!from.Exists || from.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                Directory.CreateDirectory(Path.Combine(dir, sub));
                foreach (var f in from.EnumerateFiles())
                    if (!f.Attributes.HasFlag(FileAttributes.ReparsePoint)) Copy(f.FullName, Path.Combine(dir, sub, f.Name));
            }
        }
        File.WriteAllText(mark, "");
    }

    static void Copy(string from, string to)
    {
        try { if (File.Exists(from) && !File.Exists(to)) File.Copy(from, to); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
