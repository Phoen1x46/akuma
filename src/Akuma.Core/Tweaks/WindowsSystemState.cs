using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Microsoft.Win32;

namespace Akuma.Core.Tweaks;

/// <summary>The real PC: registry values, service start modes (sc.exe) and Task Scheduler tasks (COM).</summary>
public sealed class WindowsSystemState : ISystemState
{
    static readonly TimeSpan ServiceWait = TimeSpan.FromSeconds(20);

    public ActionState Read(TweakAction a) => a switch
    {
        RegistryAction { Item: { } item } r => new(true, GetItem(ReadValue(r), item)),
        RegistryAction r => new(true, ReadValue(r)),
        StartupApprovedAction m => new(true, ReadMark(m)),
        ServiceAction s => ReadService(s.Name),
        TaskAction k => ReadTask(k.Path),
        _ => throw new NotSupportedException(a.GetType().Name),
    };

    public void Write(TweakAction a, ActionState s)
    {
        switch (a)
        {
            case RegistryAction { Item: { } item } r: WriteValue(r, SetItem(ReadValue(r), item, s.Value)); break;
            case RegistryAction r: WriteValue(r, s.Value); break;
            case StartupApprovedAction m: WriteMark(m, s.Value); break;
            case ServiceAction v: WriteService(v.Name, s); break;
            case TaskAction k: WriteTask(k.Path, bool.Parse(s.Value!)); break;
            default: throw new NotSupportedException(a.GetType().Name);
        }
    }

    // ── registry ──

    static (RegistryKey Hive, string Sub) Split(string path)
    {
        int i = path.IndexOf('\\');
        var hive = path[..i].ToUpperInvariant() switch
        {
            "HKCU" => RegistryHive.CurrentUser,
            "HKLM" => RegistryHive.LocalMachine,
            var h => throw new ArgumentException($"Неизвестный раздел реестра: {h}"),
        };
        return (RegistryKey.OpenBaseKey(hive, RegistryView.Registry64), path[(i + 1)..]);
    }

    static string? ReadValue(RegistryAction r)
    {
        var (hive, sub) = Split(r.Path);
        using (hive)
        using (var key = hive.OpenSubKey(sub))
            return key?.GetValue(r.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) switch
            {
                null => null,
                int n when r.Kind == RegKind.Dword => ((uint)n).ToString(),
                string v when r.Kind == RegKind.String => v,
                // another kind (REG_SZ where a DWORD is expected, REG_BINARY…): refused before anything changes
                _ => throw new InvalidOperationException($"Значение {r.Name} в реестре другого типа — Akuma его не меняет"),
            };
    }

    static void WriteValue(RegistryAction r, string? value)
    {
        var (hive, sub) = Split(r.Path);
        using (hive)
        {
            if (value is null)
            {
                using var existing = hive.OpenSubKey(sub, writable: true);
                existing?.DeleteValue(r.Name, throwOnMissingValue: false);
                return;
            }
            using var key = hive.CreateSubKey(sub, writable: true);
            if (r.Kind == RegKind.Dword) key.SetValue(r.Name, unchecked((int)uint.Parse(value)), RegistryValueKind.DWord);
            else key.SetValue(r.Name, value, RegistryValueKind.String);
        }
    }

    // «a=1;b=2;» lists: only the item's own segment is touched, every other byte stays as it was

    static int FindItem(List<string> segments, string item) => segments.FindIndex(seg =>
    {
        int eq = seg.IndexOf('=');
        return eq > 0 && seg[..eq].Trim().Equals(item, StringComparison.OrdinalIgnoreCase);
    });

    static string? GetItem(string? value, string item)
    {
        var segments = (value ?? "").Split(';').ToList();
        int i = FindItem(segments, item);
        return i < 0 ? null : segments[i][(segments[i].IndexOf('=') + 1)..].Trim();
    }

    /// <summary>The list with one item set (or removed when null); null when nothing is left.</summary>
    static string? SetItem(string? value, string item, string? itemValue)
    {
        var segments = (value ?? "").Split(';').ToList();
        int i = FindItem(segments, item);
        string result;
        if (itemValue is null)
        {
            if (i < 0) return value;
            segments.RemoveAt(i);
            result = string.Join(';', segments);
        }
        else if (i >= 0)
        {
            segments[i] = segments[i][..(segments[i].IndexOf('=') + 1)] + itemValue;
            result = string.Join(';', segments);
        }
        else
        {
            string head = value ?? "";
            result = head + (head.Length == 0 || head.EndsWith(';') ? "" : ";") + $"{item}={itemValue};";
        }
        return result.Trim(';', ' ').Length == 0 ? null : result;
    }

    // ── startup marks (REG_BINARY as hex) ──

    static string? ReadMark(StartupApprovedAction m)
    {
        var (hive, sub) = Split(m.ApprovedPath);
        using (hive)
        using (var key = hive.OpenSubKey(sub))
            return key?.GetValue(m.Name) switch
            {
                null => null,
                byte[] bytes => Convert.ToHexString(bytes),
                _ => throw new InvalidOperationException($"Отметка автозагрузки {m.Name} другого типа — Akuma её не меняет"),
            };
    }

    static void WriteMark(StartupApprovedAction m, string? hex)
    {
        var (hive, sub) = Split(m.ApprovedPath);
        using (hive)
        {
            if (hex is null)
            {
                using var existing = hive.OpenSubKey(sub, writable: true);
                existing?.DeleteValue(m.Name, throwOnMissingValue: false);
                return;
            }
            using var key = hive.CreateSubKey(sub, writable: true);
            key.SetValue(m.Name, Convert.FromHexString(hex), RegistryValueKind.Binary);
        }
    }

    // ── services ──

    /// <summary>Start mode from a service's registry key (Start, DelayedAutostart); null — not a service key.</summary>
    internal static StartMode? ModeOf(RegistryKey key) => key.GetValue("Start") is not int start ? null : start switch
    {
        2 when key.GetValue("DelayedAutostart") is 1 => StartMode.AutomaticDelayed,
        2 => StartMode.Automatic,
        3 => StartMode.Manual,
        4 => StartMode.Disabled,
        _ => StartMode.Automatic, // boot/system drivers: not something the catalog touches
    };

    static ActionState ReadService(string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}");
        if (key is null || ModeOf(key) is not { } mode) return new(false, null);
        bool running;
        try
        {
            using var sc = new ServiceController(name);
            running = sc.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;
        }
        catch (InvalidOperationException) { return new(false, null); }
        return new(true, mode.ToString(), running);
    }

    static void WriteService(string name, ActionState s)
    {
        var mode = Enum.Parse<StartMode>(s.Value!);
        string start = mode switch
        {
            StartMode.Automatic => "auto",
            StartMode.AutomaticDelayed => "delayed-auto",
            StartMode.Manual => "demand",
            _ => "disabled",
        };
        RunSc("config", name, "start=", start);

        if (s.Running is not bool want) return;
        using var sc = new ServiceController(name);
        sc.Refresh();
        bool running = sc.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;
        if (want == running) return;
        if (want) { sc.Start(); sc.WaitForStatus(ServiceControllerStatus.Running, ServiceWait); }
        // dependants are not stopped along with it: a service that others need fails here and is rolled back
        else { sc.Stop(stopDependentServices: false); sc.WaitForStatus(ServiceControllerStatus.Stopped, ServiceWait); }
    }

    static readonly Lazy<System.Text.Encoding> OemEncoding = new(() =>
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        try { return System.Text.Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return System.Text.Encoding.UTF8; }
    });

    static void RunSc(params string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // console tools write in the OEM code page (cp866 on Russian Windows), not UTF-8
            StandardOutputEncoding = OemEncoding.Value,
            StandardErrorEncoding = OemEncoding.Value,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("sc.exe не запустился");
        string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"sc.exe {string.Join(' ', args)}: {output.Trim()}");
    }

    // ── tasks ──

    static dynamic? FindTask(string path)
    {
        int i = path.LastIndexOf('\\');
        string folder = i <= 0 ? "\\" : path[..i], name = path[(i + 1)..];
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        scheduler.Connect();
        try { return scheduler.GetFolder(folder).GetTask(name); }
        catch (COMException) { return null; } // no such folder or task on this PC
        catch (FileNotFoundException) { return null; }
    }

    static ActionState ReadTask(string path) =>
        FindTask(path) is { } task ? new(true, ((bool)task.Enabled).ToString()) : new(false, null);

    static void WriteTask(string path, bool enabled)
    {
        var task = FindTask(path) ?? throw new InvalidOperationException($"Нет задачи {path}");
        task.Enabled = enabled;
    }
}
