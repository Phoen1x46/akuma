using System.ComponentModel;
using System.Diagnostics;
using Akuma.Core.Games;

namespace Akuma.Core.Background;

public sealed record ProcSample(int Pid, string Name, string? Path, double CpuMs, long MemoryBytes, bool Estimated = false);

/// <summary>All processes of one program (Chrome's dozen helpers are one row). Cpu — % of the whole machine.</summary>
public sealed record ProcessGroup(
    string Name, string Title, string? Publisher, int Count, long MemoryBytes, double Cpu, bool Protected, bool Windows, string? Path, bool Estimated = false);

public static class ProcessGroups
{
    public static IReadOnlyList<ProcessGroup> Top(
        IReadOnlyList<ProcSample> before, IReadOnlyList<ProcSample> after, double intervalMs, int cores, int selfPid, string windowsDir, int n = 15)
    {
        var cpuBefore = before.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First().CpuMs);
        return after
            .Where(p => p.Pid is not (0 or 4) && p.Pid != selfPid)
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                double cpuMs = g.Sum(p => cpuBefore.TryGetValue(p.Pid, out var b) ? Math.Max(0, p.CpuMs - b) : 0);
                var path = g.First().Path;
                if (g.Any(p => !string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase))) path = null;
                var name = g.First().Name;
                return new ProcessGroup(
                    name, ProtectedNames.Label(name, path), null, g.Count(), g.Sum(p => p.MemoryBytes),
                    intervalMs > 0 ? Math.Round(cpuMs / intervalMs / cores * 100, 1) : 0,
                    g.Any(p => ProtectedNames.IsProtected(p.Name) || ProtectedNames.IsProtectedPath(p.Path)),
                    g.Any(p => IsWindows(name, p.Path, windowsDir)), path, g.Any(p => p.Estimated));
            })
            .OrderByDescending(g => g.MemoryBytes).ThenByDescending(g => g.Cpu)
            .Take(n)
            .ToList();
    }

    // the WebView2 runtime draws the windows of many programs, Akuma's included: ending it breaks them all
    public static bool IsShared(string name) => Shared.Contains(name);

    static readonly HashSet<string> Shared = new(StringComparer.OrdinalIgnoreCase) { "msedgewebview2" };

    static bool IsWindows(string name, string? path, string windowsDir) =>
        SessionAnalyzer.IsWindowsPart(name) || Shared.Contains(name)
        || path is not null && path.StartsWith(windowsDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    internal static Dictionary<int, long> PrivateMemory()
    {
        try
        {
            using var query = new Telemetry.PdhQuery();
            var ids = query.TryAdd(@"\Process(*)\ID Process");
            var bytes = query.TryAdd(@"\Process(*)\Working Set - Private");
            if (ids is null || bytes is null) return [];
            query.Collect();
            var a = ids.Instances();
            var b = bytes.Instances();
            if (a.Count != b.Count) return [];
            Dictionary<int, long> result = [];
            for (int i = 0; i < a.Count; i++)
                if (a[i].Instance == b[i].Instance && a[i].Value > 0 && b[i].Value >= 0)
                    result[(int)a[i].Value] = (long)b[i].Value;
            return result;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or DllNotFoundException or EntryPointNotFoundException)
        {
            return [];
        }
    }

    /// <summary>Every process right now; ones we may not look into are skipped.</summary>
    public static IReadOnlyList<ProcSample> Snapshot()
    {
        var ram = PrivateMemory();
        var list = new List<ProcSample>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    bool found = ram.TryGetValue(p.Id, out var bytes);
                    list.Add(new(p.Id, p.ProcessName, WindowsProbe.ImagePath((uint)p.Id), p.TotalProcessorTime.TotalMilliseconds, found ? bytes : p.WorkingSet64, !found));
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException) { }
            }
        }
        return list;
    }

    /// <summary>
    /// Ends every process of that name. Protected programs and Windows' own parts are refused before anything is ended.
    /// Not undoable: the UI says so before calling it.
    /// </summary>
    public static (int Killed, int Failed) Kill(string name, int selfPid, string expectedPath)
    {
        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (ProtectedNames.IsProtected(name)) throw new InvalidOperationException("Akuma не трогает защищённые программы");
        if (SessionAnalyzer.IsWindowsPart(name) || Shared.Contains(name)) throw new InvalidOperationException("Это часть Windows — закрывать её не нужно");
        if (string.IsNullOrWhiteSpace(expectedPath) || !Path.IsPathFullyQualified(expectedPath)
            || !string.Equals(Path.GetFileNameWithoutExtension(expectedPath), name, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Обнови список процессов и проверь путь к программе.");
        var all = Process.GetProcessesByName(name);
        try
        {
            foreach (var p in all)
            {
                var path = WindowsProbe.ImagePath((uint)p.Id);
                if (p.Id == selfPid || path is null || !expectedPath.Equals(path, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Процессы с одинаковым именем из разных папок. Закрой нужную программу вручную.");
                if (ProtectedNames.IsProtectedPath(path)) throw new InvalidOperationException("Akuma не трогает защищённые программы");
                if (IsWindows(name, path, windowsDir)) throw new InvalidOperationException("Это часть Windows — закрывать её не нужно");
            }
            int killed = 0, failed = 0;
            foreach (var p in all)
            {
                try { p.Kill(); if (p.WaitForExit(3000)) killed++; else failed++; }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException) { failed++; }
            }
            return (killed, failed);
        }
        finally { foreach (var p in all) p.Dispose(); }
    }
}
