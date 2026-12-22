using System.Runtime.InteropServices;
using System.Security;

namespace Akuma.Core.Setup;

/// <summary>
/// Akuma starts with Windows into the tray, so a game is recorded even if nobody opened Akuma. A scheduled task and not the
/// Run key: Akuma needs administrator rights, and Windows silently skips such programs in Run. Only the copy in Program Files
/// is ever registered — an ordinary program cannot replace it and get those rights at the next sign-in.
/// </summary>
public static class Autostart
{
    public const string TrayArgument = "--tray";
    const string Prefix = "Akuma (";
    const int CreateOrUpdate = 6, InteractiveToken = 3, IncludeHidden = 1;

    /// <summary>One task per Windows user; the name is what «Автозагрузка» and Task Scheduler show.</summary>
    public static string TaskName(string user) => $"{Prefix}{user})";

    /// <summary>
    /// 20 s after sign-in: the taskbar must be ready, or the tray icon is lost. No time limit (the default stops a task after
    /// 3 days), normal priority (the default is below normal) and no battery conditions.
    /// </summary>
    public static string TaskXml(string exe, string sid) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Author>Akuma</Author><Description>Запускает Akuma в трее при входе в Windows, чтобы игры записывались сами. Выключается в Akuma: «Настройки».</Description></RegistrationInfo>
          <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{sid}</UserId><Delay>PT20S</Delay></LogonTrigger></Triggers>
          <Principals><Principal id="Author"><UserId>{sid}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
            <Priority>5</Priority>
          </Settings>
          <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{TrayArgument}</Arguments><WorkingDirectory>{SecurityElement.Escape(Path.GetDirectoryName(exe))}</WorkingDirectory></Exec></Actions>
        </Task>
        """;

    /// <summary>On — the task exists, is enabled (it can also be switched off in Task Scheduler) and starts this very exe.</summary>
    public static bool IsOn(string user, string exe)
    {
        try
        {
            var task = Root().GetTask(TaskName(user));
            return (bool)task.Enabled && Starts(task, exe);
        }
        catch (Exception ex) when (ex is FileNotFoundException or COMException) { return false; } // no such task
    }

    public static void Enable(string user, string sid, string exe) =>
        Root().RegisterTask(TaskName(user), TaskXml(exe, sid), CreateOrUpdate, null, null, InteractiveToken);

    public static void Disable(string user)
    {
        try { Root().DeleteTask(TaskName(user), 0); }
        catch (FileNotFoundException) { } // already gone
    }

    /// <summary>Uninstalling: the tasks of every user that start this copy.</summary>
    public static void RemoveAll(string exe)
    {
        dynamic root = Root();
        var names = new List<string>();
        foreach (dynamic task in root.GetTasks(IncludeHidden))
        {
            string name = task.Name;
            if (name.StartsWith(Prefix, StringComparison.Ordinal) && Starts(task, exe)) names.Add(name);
        }
        foreach (var name in names) root.DeleteTask(name, 0);
    }

    static bool Starts(dynamic task, string exe)
    {
        foreach (dynamic action in task.Definition.Actions)
            if ((int)action.Type == 0 && string.Equals(((string?)action.Path)?.Trim('"'), exe, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static dynamic Root()
    {
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        scheduler.Connect();
        return scheduler.GetFolder("\\");
    }
}
