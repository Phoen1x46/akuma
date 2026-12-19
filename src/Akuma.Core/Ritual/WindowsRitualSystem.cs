using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Akuma.Core.Games;

namespace Akuma.Core.Ritual;

public sealed partial class WindowsRitualSystem : IRitualSystem
{
    public IReadOnlyList<RitualProgram> Running()
    {
        var list = new List<RitualProgram>();
        foreach (var p in Process.GetProcesses())
            using (p)
                if (WindowsProbe.ImagePath((uint)p.Id) is { } path) list.Add(new(p.ProcessName, path));
        return list;
    }

    /// <summary>Asks each window to close (the program may save), then ends what is still running after 5 s.</summary>
    public bool Close(string name, string expectedPath)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        if (ProtectedNames.IsProtected(name) || SessionAnalyzer.IsWindowsPart(name)
            || Background.ProcessGroups.IsShared(name) || string.IsNullOrWhiteSpace(expectedPath)
            || expectedPath.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) return false;
        // a process of the same name inside a protected program's folder, or whose file is unknown, is left alone
        var all = Process.GetProcessesByName(name);
        var procs = all.Where(p => p.Id != Environment.ProcessId && WindowsProbe.ImagePath((uint)p.Id) is { } path
            && string.Equals(path, expectedPath, StringComparison.OrdinalIgnoreCase) && !ProtectedNames.IsProtectedPath(path)).ToArray();
        if (procs.Length == 0 || procs.Length < all.Length) { foreach (var p in all) p.Dispose(); return false; }
        try
        {
            foreach (var p in procs) TryDo(() => p.CloseMainWindow());
            var until = DateTime.UtcNow.AddSeconds(5);
            foreach (var p in procs) TryDo(() => p.WaitForExit((int)Math.Max(0, (until - DateTime.UtcNow).TotalMilliseconds)));
            foreach (var p in procs) TryDo(() => { if (!p.HasExited) { p.Kill(); p.WaitForExit(3000); } });
            return procs.All(p => { try { return p.HasExited; } catch (InvalidOperationException) { return true; } });
        }
        finally { foreach (var p in all) p.Dispose(); }
    }

    static void TryDo(Action a)
    {
        try { a(); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException) { }
    }

    /// <summary>Through Explorer: the program starts as the signed-in user, not with Akuma's administrator rights.</summary>
    public void Launch(string path)
    {
        if (!File.Exists(path)) throw new InvalidOperationException($"Нет файла {path}");
        using var _ = Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { ArgumentList = { path }, UseShellExecute = false });
    }

    public string? ActiveScheme() => ParseGuids(PowerCfg("/getactivescheme")).FirstOrDefault();

    public IReadOnlyList<string> Schemes() => ParseGuids(PowerCfg("/list")).Distinct().ToList();

    public void SetScheme(string guid) => PowerCfg("/setactive", guid);

    public static IReadOnlyList<string> ParseGuids(string output) =>
        Guid().Matches(output).Select(m => m.Value.ToLowerInvariant()).ToList();

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex Guid();

    static string PowerCfg(params string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("powercfg не запустился");
        string output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"powercfg {string.Join(' ', args)}: код {p.ExitCode}");
        return output;
    }
}
