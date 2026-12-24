namespace Akuma.Core.Setup;

/// <summary>Where Akuma is installed. Machine() — the real places; tests pass temporary folders.</summary>
public sealed record SetupPaths(string InstallDir, string StartMenuDir, string DesktopDir)
{
    public static SetupPaths Machine() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Akuma"),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
        // installed with an administrator's password: their desktop is not the one the player sees
        Environment.GetFolderPath(SystemInfo.SessionUser.Other() is null ? Environment.SpecialFolder.DesktopDirectory : Environment.SpecialFolder.CommonDesktopDirectory));

    /// <summary>The launcher: what shortcuts, the task at sign-in and «Приложения» start.</summary>
    public string Exe => Path.Combine(InstallDir, Installer.ExeName);

    /// <summary>The program itself; only the launcher starts it.</summary>
    public string App => Path.Combine(InstallDir, Installer.AppFolder, Installer.ExeName);
}

public enum Offer { Install, Update, OpenInstalled }

/// <summary>
/// Akuma installs itself: a copy in Program Files, shortcuts in Start and on the desktop, a line in «Приложения».
/// It is two files: Akuma.exe, a native launcher that clears the environment (src/Akuma.Launcher), and app\Akuma.exe, the program.
/// Uninstalling takes back exactly that — the folder (with PresentMon in it), the shortcuts that lead there and the line.
/// </summary>
public static class Installer
{
    public const string ExeName = "Akuma.exe", AppFolder = "app";
    const string Link = "Akuma.lnk";
    const long LauncherLimit = 5 << 20;

    /// <summary>Major.Minor.Build only: the exe says 0.8.0.0, the registry "0.8.0" (and Version rates 0.8.0 below 0.8.0.0).</summary>
    static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    /// <param name="newerBuild">this exe was built later than the installed one: a fixed build released under the same
    /// version number (otherwise those who installed the first one would never get the fix)</param>
    public static Offer Decide(Version current, Version? installed, bool newerBuild = false) =>
        installed is null ? Offer.Install
        : Three(installed) < Three(current) || (Three(installed) == Three(current) && newerBuild) ? Offer.Update
        : Offer.OpenInstalled;

    /// <summary>
    /// Whether <paramref name="app"/> is a later build than the installed copy (file times survive the zip and the copy).
    /// Both files count: before 24.12.2026 the installed Akuma.exe was the program itself, and an update may have stopped halfway.
    /// </summary>
    public static bool IsNewerBuild(string app, SetupPaths p)
    {
        static bool Newer(string from, string to) =>
            !File.Exists(to) || File.GetLastWriteTimeUtc(from) - File.GetLastWriteTimeUtc(to) > TimeSpan.FromMinutes(1);
        // a newer launcher alone counts only next to a program that is not older: a build may come with a ready launcher
        try { return Newer(app, p.App) || (!Newer(p.App, app) && Newer(LauncherOf(app), p.Exe)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public static bool IsInstalledCopy(string exe, SetupPaths p) => Same(exe, p.Exe) || Same(exe, p.App);

    static bool Same(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>The Akuma.exe that starts this program: one folder above app\Akuma.exe. A development build has none and is its own.</summary>
    public static string LauncherOf(string app)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(app))!;
        var launcher = Path.Combine(Path.GetDirectoryName(dir) ?? dir, ExeName);
        return Path.GetFileName(dir).Equals(AppFolder, StringComparison.OrdinalIgnoreCase) && File.Exists(launcher) ? launcher : app;
    }

    /// <summary>
    /// The installed version, or null when there is none: a line left in the registry without the exe, or the launcher without its
    /// program (an antivirus or a person removed it). The single Akuma.exe of older versions is told apart from it by its size.
    /// </summary>
    public static string? InstalledVersion(SetupPaths p, IUninstallEntry entry) =>
        File.Exists(p.Exe) && (File.Exists(p.App) || new FileInfo(p.Exe).Length > LauncherLimit) ? entry.Version() : null;

    /// <param name="sourceApp">the running app\Akuma.exe; its launcher lies one folder above</param>
    public static void Install(string sourceApp, SetupPaths p, bool desktop, string version, IUninstallEntry entry)
    {
        if (!IsInstalledCopy(sourceApp, p))
        {
            string launcher = LauncherOf(sourceApp);
            if (Same(launcher, sourceApp)) throw new InvalidOperationException("Рядом нет файла Akuma.exe, который запускает программу. Распакуй архив целиком и начни с него.");
            Directory.CreateDirectory(Path.GetDirectoryName(p.App)!);
            string freshApp = p.App + ".new", freshLauncher = p.Exe + ".new";
            try
            {
                // both copies are ready before anything is replaced: a full disk leaves the installed Akuma as it was
                CopyWithoutMark(sourceApp, freshApp);
                CopyWithoutMark(launcher, freshLauncher);
                try
                {
                    // the launcher last: it is useless without the program, and the old single Akuma.exe works without either
                    File.Move(freshApp, p.App, overwrite: true);
                    File.Move(freshLauncher, p.Exe, overwrite: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new InvalidOperationException("Akuma сейчас запущена — закрой её (значок в трее → «Выход») и нажми «Повторить»", ex);
                }
            }
            finally
            {
                File.Delete(freshApp);
                File.Delete(freshLauncher);
            }
        }

        // first the line in «Приложения»: if a shortcut fails, the program that is already here can still be updated and removed
        entry.Write(new Dictionary<string, object>
        {
            ["DisplayName"] = "Akuma",
            ["DisplayVersion"] = version,
            ["Publisher"] = "Akuma",
            ["DisplayIcon"] = p.Exe,
            ["InstallLocation"] = p.InstallDir,
            ["UninstallString"] = $"\"{p.Exe}\" --uninstall",
            ["NoModify"] = 1,
            ["NoRepair"] = 1,
            ["EstimatedSize"] = (int)((new FileInfo(p.Exe).Length + new FileInfo(p.App).Length) / 1024),
        });
        ShellLink.Create(Path.Combine(p.StartMenuDir, Link), p.Exe, p.InstallDir, "Akuma — демон-хранитель ПК");
        if (!desktop) return;
        try { ShellLink.Create(Path.Combine(p.DesktopDir, Link), p.Exe, p.InstallDir, "Akuma — демон-хранитель ПК"); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException) { } // a locked desktop: «Пуск» is enough
    }

    static void CopyWithoutMark(string from, string to)
    {
        File.Copy(from, to, overwrite: true);
        try { File.Delete(to + ":Zone.Identifier"); } catch (IOException) { } // the «downloaded from the internet» mark stays behind
    }

    /// <summary>Removes the shortcuts that lead to the installed exe and the «Приложения» line; returns the folder to delete after exit.</summary>
    public static string Uninstall(SetupPaths p, IUninstallEntry entry)
    {
        // the shortcut may lie on the common desktop: installed with an administrator's password for another user
        var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        foreach (var lnk in new[] { Path.Combine(p.StartMenuDir, Link), Path.Combine(p.DesktopDir, Link), Path.Combine(common, Link) })
            if (File.Exists(lnk) && ShellLink.TargetOf(lnk) is { } target && IsInstalledCopy(target, p))
                File.Delete(lnk);
        entry.Delete();
        return p.InstallDir;
    }

    /// <summary>
    /// cmd arguments that delete the install folder: every 2 s for up to a minute, until this exe has exited and the folder is gone.
    /// Only the install folder (a full path ending in \Akuma) is accepted; ping is called by its full path, never from the working folder.
    /// </summary>
    public static string RemoveFolderCommand(string dir, SetupPaths p)
    {
        string full = Path.GetFullPath(dir).TrimEnd('\\');
        if (!Path.IsPathFullyQualified(dir) || !string.Equals(Path.GetFileName(full), "Akuma", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(full, Path.GetFullPath(p.InstallDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Akuma удаляет только свою папку");
        string ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");
        return $"/d /c for /l %i in (1,1,30) do @(\"{ping}\" -n 3 127.0.0.1 >nul & rmdir /s /q \"{full}\" 2>nul & if not exist \"{full}\" exit)";
    }
}
