using static System.Environment;

namespace Akuma.Core.Setup;

/// <summary>
/// Windows finds some of its folders through variables an ordinary program can change for the user: with PUBLIC, ProgramData or
/// USERPROFILE set to something else, Akuma — an administrator — would create and delete its files there. Without them Windows
/// names the real folders, and those are written back for the programs Akuma starts and for %VAR% in the user's commands.
/// </summary>
public static class WindowsFolders
{
    static readonly string[] Names =
    [
        "ALLUSERSPROFILE", "ProgramData", "PUBLIC", "USERPROFILE", "HOMEDRIVE", "HOMEPATH", "APPDATA", "LOCALAPPDATA",
        "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432",
    ];

    /// <summary>The first thing a program with rights does, before any folder is asked for.</summary>
    public static void SetVariables()
    {
        // the others are found through it, so it is set and not only removed
        SetEnvironmentVariable("SystemDrive", Path.GetPathRoot(SystemDirectory)!.TrimEnd('\\'));
        foreach (var name in Names) SetEnvironmentVariable(name, null);
        foreach (var (name, value) in Real()) SetEnvironmentVariable(name, value);
    }

    static List<(string Name, string Value)> Real()
    {
        string profile = GetFolderPath(SpecialFolder.UserProfile), drive = Path.GetPathRoot(profile) ?? "";
        string files = GetFolderPath(SpecialFolder.ProgramFiles), common = GetFolderPath(SpecialFolder.CommonProgramFiles);
        var data = GetFolderPath(SpecialFolder.CommonApplicationData);
        return
        [
            ("ALLUSERSPROFILE", data), ("ProgramData", data),
            ("PUBLIC", Path.GetDirectoryName(GetFolderPath(SpecialFolder.CommonDesktopDirectory)) ?? ""),
            ("USERPROFILE", profile), ("HOMEDRIVE", drive.TrimEnd('\\')), ("HOMEPATH", drive.Length > 0 ? profile[(drive.Length - 1)..] : ""),
            ("APPDATA", GetFolderPath(SpecialFolder.ApplicationData)), ("LOCALAPPDATA", GetFolderPath(SpecialFolder.LocalApplicationData)),
            ("ProgramFiles", files), ("ProgramW6432", files), ("ProgramFiles(x86)", GetFolderPath(SpecialFolder.ProgramFilesX86)),
            ("CommonProgramFiles", common), ("CommonProgramW6432", common), ("CommonProgramFiles(x86)", GetFolderPath(SpecialFolder.CommonProgramFilesX86)),
        ];
    }
}
