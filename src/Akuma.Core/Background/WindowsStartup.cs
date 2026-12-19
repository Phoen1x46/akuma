using System.Runtime.InteropServices;
using Akuma.Core.Tweaks;
using Microsoft.Win32;

namespace Akuma.Core.Background;

/// <summary>
/// Reads the places programs start from: the Run keys, the two Startup folders and Task Scheduler tasks that run at
/// sign-in or boot (Windows' own \Microsoft\ tasks excluded). Only reads; a place that cannot be read is skipped.
/// </summary>
public static class WindowsStartup
{
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static IReadOnlyList<StartupEntry> Read() => Read(out _);

    /// <summary>complete = every startup place was read (a place Windows refused leaves the list short).</summary>
    public static IReadOnlyList<StartupEntry> Read(out bool complete)
    {
        var list = new List<StartupEntry>();
        bool ok = true;
        void Safe(Action read) => ok &= WindowsStartup.Safe(read);
        Safe(() => FromRun(list, "run:HKCU", Registry.CurrentUser, Run, @"HKCU\" + Approved + "Run", StartupScope.User));
        Safe(() => FromRun(list, "run:HKLM", Registry.LocalMachine, Run, @"HKLM\" + Approved + "Run", StartupScope.Machine));
        Safe(() => FromRun(list, "run32:HKLM", Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
            @"HKLM\" + Approved + "Run32", StartupScope.Machine));
        Safe(() => FromFolder(list, "folder:user", Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            @"HKCU\" + Approved + "StartupFolder", StartupScope.User));
        Safe(() => FromFolder(list, "folder:common", Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
            @"HKLM\" + Approved + "StartupFolder", StartupScope.Machine));
        Safe(() => FromTasks(list));
        complete = ok;
        return list;
    }

    static bool Safe(Action read)
    {
        try { read(); return true; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or COMException) { return false; }
    }

    static void FromRun(List<StartupEntry> list, string prefix, RegistryKey hive, string path, string approved, StartupScope scope)
    {
        using var key = hive.OpenSubKey(path);
        if (key is null) return;
        foreach (var name in key.GetValueNames())
        {
            if (name.Length == 0 || key.GetValue(name) is not string command || command.Length == 0) continue;
            list.Add(new($"{prefix}:{name}", name, command, StartupSource.Run, scope,
                new StartupApprovedAction(approved, name, command)));
        }
    }

    static void FromFolder(List<StartupEntry> list, string prefix, string folder, string approved, StartupScope scope)
    {
        if (folder.Length == 0 || !Directory.Exists(folder)) return;
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(file);
            if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            // a shortcut is judged by what it starts: «Замок.lnk» may point at VPN-Lock.exe
            var command = name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutCommand(file) ?? file : file;
            list.Add(new($"{prefix}:{name}", Path.GetFileNameWithoutExtension(file), command, StartupSource.Folder, scope,
                new StartupApprovedAction(approved, name, $"{file} {command}")));
        }
    }

    /// <summary>«"target" arguments» of a .lnk file; null when it cannot be read or points nowhere.</summary>
    public static string? ShortcutCommand(string lnk)
    {
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic sc = shell.CreateShortcut(lnk);
            string target = sc.TargetPath;
            string args = sc.Arguments;
            return string.IsNullOrWhiteSpace(target) ? null : $"\"{target}\" {args}".Trim();
        }
        catch (COMException) { return null; }
    }

    /// <summary>Every program a task starts: «"a.exe" -x ; "b.exe"». Task Scheduler may keep the path already in quotes.</summary>
    public static string TaskCommand(IEnumerable<(string Path, string? Args)> actions) =>
        string.Join(" ; ", actions.Select(a => $"\"{a.Path.Trim().Trim('"')}\" {a.Args}".Trim()));

    const int TriggerBoot = 8, TriggerLogon = 9, ActionExec = 0;

    static void FromTasks(List<StartupEntry> list)
    {
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        scheduler.Connect();
        Walk(list, scheduler.GetFolder("\\"));
    }

    static void Walk(List<StartupEntry> list, dynamic folder)
    {
        string path = folder.Path;
        if (path.StartsWith(@"\Microsoft", StringComparison.OrdinalIgnoreCase)) return;
        foreach (dynamic task in folder.GetTasks(1)) // 1 = include hidden
        {
            try
            {
                dynamic def = task.Definition;
                bool atStart = false;
                foreach (dynamic trigger in def.Triggers)
                    if ((int)trigger.Type is TriggerBoot or TriggerLogon) atStart = true;
                if (!atStart) continue;
                var programs = new List<(string, string?)>();
                foreach (dynamic action in def.Actions)
                    if ((int)action.Type == ActionExec) programs.Add(((string)action.Path ?? "", (string?)action.Arguments));
                string command = TaskCommand(programs);
                string taskPath = task.Path;
                list.Add(new("task:" + taskPath, (string)task.Name, command, StartupSource.Task, StartupScope.Machine,
                    new TaskAction(taskPath, false, true, command)));
            }
            catch (COMException) { } // a task we may not read
        }
        foreach (dynamic sub in folder.GetFolders(0))
        {
            try { Walk(list, sub); }
            catch (COMException) { }
        }
    }
}
