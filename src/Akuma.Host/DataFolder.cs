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
    public static readonly string Root = Init();
    /// <summary>Why the protected folder could not be used (then Akuma falls back to the old folder); null when all is well.</summary>
    public static string? Problem { get; private set; }

    /// <summary>No data of this user has been moved here yet.</summary>
    public static bool FirstRun { get; private set; }

    static string Init()
    {
        try
        {
            var users = Path.Combine(Shared, "users");
            DownloadFolder.SetForeignAside(Shared);
            DownloadFolder.Prepare(users);
            var dir = Path.Combine(users, WindowsIdentity.GetCurrent().User!.Value);
            DownloadFolder.Prepare(dir);
            FirstRun = !File.Exists(Path.Combine(dir, Akuma.Core.Setup.DataMigration.Mark));
            Migrate(dir);
            return dir;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or SystemException)
        {
            Problem = $"Защищённая папка данных недоступна, Akuma работает со старой папкой: {ex.Message}";
            return Old;
        }
    }

    static void Migrate(string dir)
    {
        var skipped = Akuma.Core.Setup.DataMigration.Run(Old, dir);
        if (skipped.Count > 0)
            Problem = $"Часть данных старой версии пока не перенесена (занята другой программой): {string.Join(", ", skipped.Take(5))}" +
                      (skipped.Count > 5 ? $" и ещё {skipped.Count - 5}" : "") + ". Akuma попробует снова при следующем запуске.";
    }
}
