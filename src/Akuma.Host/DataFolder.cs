using System.Security.Principal;
using Akuma.Core.Drivers;

namespace Akuma.Host;

/// <summary>
/// Where Akuma keeps its state: %ProgramData%\Akuma\users\&lt;SID&gt;, writable only by administrators and SYSTEM.
/// Akuma runs elevated, so its journals, ritual list and NVIDIA backups must not sit where the user's
/// ordinary programs could rewrite them (0.9.x used %LOCALAPPDATA%\Akuma; its files are copied over once).
/// </summary>
internal static class DataFolder
{
    public static readonly string Old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Akuma");
    public static readonly string Shared = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Akuma");
    /// <summary>Used when %ProgramData%\Akuma cannot be: another program made it first and keeps it busy. Above Root: Init needs it.</summary>
    public static readonly string Spare = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Akuma Data");
    public static readonly string Root = Init();

    public static string SpareOfUser => Path.Combine(Spare, WindowsIdentity.GetCurrent().User!.Value);

    /// <summary>Why the usual protected folder could not be used (then Akuma falls back to a spare one); null when all is well.</summary>
    public static string? Problem { get; private set; }

    /// <summary>No data of this user has been moved here yet.</summary>
    public static bool FirstRun { get; private set; }

    static string Init()
    {
        try
        {
            DownloadFolder.SetForeignAside(Shared);
            DownloadFolder.Prepare(Path.Combine(Shared, "users"));
            return Open(Path.Combine(Shared, "users"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or SystemException)
        {
            // any program may create %ProgramData%\Akuma first and keep it busy; in Program Files none can. An elevated Akuma must not
            // work with the old folder, where the same program could rewrite its journals.
            if (Environment.IsPrivilegedProcess)
                try
                {
                    var spare = Open(Spare);
                    Problem = $"Обычная папка данных недоступна, Akuma работает с запасной ({spare}): {ex.Message}";
                    return spare;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or SystemException) { }
            Problem = $"Защищённая папка данных недоступна, Akuma работает со старой папкой: {ex.Message}";
            return Old;
        }
    }

    static string Open(string users)
    {
        var dir = Path.Combine(users, WindowsIdentity.GetCurrent().User!.Value);
        DownloadFolder.Prepare(dir);
        FirstRun = !File.Exists(Path.Combine(dir, Akuma.Core.Setup.DataMigration.Mark));
        Migrate(dir);
        return dir;
    }

    static void Migrate(string dir)
    {
        // what was written while the usual folder could not be used is newer than the old folder
        var spare = SpareOfUser;
        bool wasSpare = spare != dir && File.Exists(Path.Combine(spare, Akuma.Core.Setup.DataMigration.Mark));
        var skipped = Akuma.Core.Setup.DataMigration.Run(wasSpare ? spare : Old, dir);
        if (skipped.Count > 0)
            Problem = $"Часть данных старой версии пока не перенесена (занята другой программой): {string.Join(", ", skipped.Take(5))}" +
                      (skipped.Count > 5 ? $" и ещё {skipped.Count - 5}" : "") + ". Akuma попробует снова при следующем запуске.";
    }
}
