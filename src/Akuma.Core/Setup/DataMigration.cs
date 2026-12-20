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

    /// <summary>The interface settings have their own mark: 0.9.5 set <see cref="Mark"/> without moving them at all.</summary>
    public const string SettingsMark = ".settings-migrated";
    /// <summary>In the returned list when the settings are still waiting: until then the old profile stays in use,
    /// so nothing the user changes meanwhile is overwritten by the move that follows.</summary>
    public const string SettingsLabel = "настройки интерфейса";
    // set while a settings copy failed: the next start replaces whatever empty profile WebView2 made in between
    const string SettingsPending = ".settings-pending";

    /// <returns>Names that could not be copied this time (empty when the move is complete).</returns>
    public static IReadOnlyList<string> Run(string oldDir, string newDir)
    {
        var skipped = new List<string>();
        bool usable = Directory.Exists(oldDir) && !IsLink(oldDir);
        if (!File.Exists(Path.Combine(newDir, Mark)))
        {
            if (usable)
            {
                foreach (var name in Files) Copy(Path.Combine(oldDir, name), Path.Combine(newDir, name), name, skipped);
                foreach (var sub in Folders) CopyFolder(Path.Combine(oldDir, sub), Path.Combine(newDir, sub), sub, recursive: false, skipped);
            }
            if (skipped.Count == 0) File.WriteAllText(Path.Combine(newDir, Mark), "");
        }
        if (!File.Exists(Path.Combine(newDir, SettingsMark)))
        {
            if (!usable || MoveSettings(oldDir, newDir)) File.WriteAllText(Path.Combine(newDir, SettingsMark), "");
            else skipped.Add(SettingsLabel);
        }
        return skipped;
    }

    /// <summary>
    /// All of the old local storage or nothing: copied into a side folder first and put in place only when every file made it.
    /// A profile already there is kept — unless it was made after an earlier failed attempt (then it holds only defaults).
    /// </summary>
    static bool MoveSettings(string oldDir, string newDir)
    {
        var from = Path.Combine(oldDir, LocalStorage);
        var to = Path.Combine(newDir, LocalStorage);
        var pending = Path.Combine(newDir, SettingsPending);
        if (!Directory.Exists(from) || IsLink(from)) return true;              // nothing to move
        if (Directory.Exists(to) && !File.Exists(pending)) return true;        // the new profile has its own settings
        var side = to + ".incoming";
        try
        {
            if (Directory.Exists(side)) Directory.Delete(side, true);
            var failed = new List<string>();
            CopyFolder(from, side, "", recursive: true, failed);
            if (failed.Count > 0) throw new IOException("locked");
            if (Directory.Exists(to)) Directory.Delete(to, true);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            Directory.Move(side, to);
            File.Delete(pending);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { if (Directory.Exists(side)) Directory.Delete(side, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            try { File.WriteAllText(pending, ""); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return false;
        }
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
