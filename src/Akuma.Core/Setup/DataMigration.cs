namespace Akuma.Core.Setup;

/// <summary>
/// Copies 0.9.x data from %LOCALAPPDATA%\Akuma into the protected data folder. Never overwrites what is already there
/// (newer sessions win), never follows links, and marks the move done only when every file was copied — a file that
/// was locked (an antivirus, a second Akuma) is tried again on the next start instead of being silently left behind.
/// </summary>
public static class DataMigration
{
    public const string Mark = ".migrated";

    static readonly string[] Files = ["journal.json", "ritual.json", "seals.json", "nvidia-journal.json", "widget.json"];
    static readonly string[] Folders = ["sessions", "backups"];
    // the interface's own settings (theme, animations, last tab) live in WebView2's local storage: only that part is
    // carried over, not the whole browser profile
    static readonly string LocalStorage = Path.Combine("WebView2", "EBWebView", "Default", "Local Storage");

    /// <returns>Names that could not be copied this time (empty when the move is complete).</returns>
    public static IReadOnlyList<string> Run(string oldDir, string newDir)
    {
        if (File.Exists(Path.Combine(newDir, Mark))) return [];
        var skipped = new List<string>();
        if (Directory.Exists(oldDir) && !IsLink(oldDir))
        {
            foreach (var name in Files) Copy(Path.Combine(oldDir, name), Path.Combine(newDir, name), name, skipped);
            foreach (var sub in Folders) CopyFolder(Path.Combine(oldDir, sub), Path.Combine(newDir, sub), sub, recursive: false, skipped);
            if (!Directory.Exists(Path.Combine(newDir, LocalStorage))) // the new profile already has its own settings: keep them
                CopyFolder(Path.Combine(oldDir, LocalStorage), Path.Combine(newDir, LocalStorage), "настройки интерфейса", recursive: true, skipped);
        }
        if (skipped.Count == 0) File.WriteAllText(Path.Combine(newDir, Mark), "");
        return skipped;
    }

    static void CopyFolder(string from, string to, string label, bool recursive, List<string> skipped)
    {
        var dir = new DirectoryInfo(from);
        if (!dir.Exists || IsLink(from)) return;
        try
        {
            Directory.CreateDirectory(to);
            foreach (var f in dir.EnumerateFiles())
                if (!f.Attributes.HasFlag(FileAttributes.ReparsePoint)) Copy(f.FullName, Path.Combine(to, f.Name), Path.Combine(label, f.Name), skipped);
            if (recursive)
                foreach (var d in dir.EnumerateDirectories())
                    CopyFolder(d.FullName, Path.Combine(to, d.Name), Path.Combine(label, d.Name), recursive, skipped);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped.Add(label); }
    }

    static void Copy(string from, string to, string label, List<string> skipped)
    {
        try { if (File.Exists(from) && !IsLink(from) && !File.Exists(to)) File.Copy(from, to); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped.Add(label); }
    }

    static bool IsLink(string path) => File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
}
