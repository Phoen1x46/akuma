using System.Diagnostics;
using System.Reflection.PortableExecutable;
using System.Text;

namespace Akuma.Core.Tests;

/// <summary>
/// The real native launcher (build.ps1 compiles it before these tests), with a copy of cmd.exe standing in for app\\Akuma.exe:
/// cmd shows exactly the environment and the command line the program would get. __COMPAT_LAYER keeps Windows from asking for rights.
/// </summary>
public sealed class LauncherTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "akuma запуск " + Guid.NewGuid().ToString("N")); // spaces and Cyrillic on purpose
    readonly string? _built = Built();
    string Launcher => Path.Combine(_root, "Akuma.exe");
    string Out => Path.Combine(_root, "app", "out.txt");

    static string? Built()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Path.Combine(dir.FullName, "src", "Akuma.Launcher") is var src && Directory.Exists(src))
                return Path.Combine(src, "bin", "Akuma.exe") is var exe && File.Exists(exe) ? exe : null;
        return null;
    }

    public LauncherTests()
    {
        if (_built is null) { Assert.Null(Environment.GetEnvironmentVariable("CI")); return; } // on GitHub it must be there
        Directory.CreateDirectory(Path.Combine(_root, "app"));
        File.Copy(_built, Launcher);
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Path.Combine(_root, "app", "Akuma.exe"));
    }

    public void Dispose()
    {
        for (int i = 0; Directory.Exists(_root); i++) // nobody waited for the program: it may still be on its way out
            try { Directory.Delete(_root, true); }
            catch (Exception ex) when (i < 100 && ex is (IOException or UnauthorizedAccessException)) { Thread.Sleep(50); }
    }

    int Run(string arguments, params (string Name, string Value)[] variables)
    {
        // hidden: the launcher hands this wish on, or cmd would open a terminal window on the screen of whoever runs the tests
        var psi = new ProcessStartInfo(Launcher, arguments) { UseShellExecute = false, WorkingDirectory = _root, WindowStyle = ProcessWindowStyle.Hidden };
        psi.Environment["__COMPAT_LAYER"] = "RunAsInvoker";
        foreach (var (name, value) in variables) psi.Environment[name] = value;
        using var p = Process.Start(psi)!;
        Assert.True(p.WaitForExit(20_000));
        return p.ExitCode;
    }

    string Written()
    {
        for (int i = 0; i < 100; i++, Thread.Sleep(50)) // the launcher does not wait for the program
            try { if (File.Exists(Out) && File.ReadAllText(Out, Encoding.Unicode) is { Length: > 0 } text) return text; }
            catch (IOException) { }
        throw new TimeoutException("the program wrote nothing");
    }

    [Fact]
    public void Only_known_variables_reach_the_program()
    {
        if (_built is null) return;
        Run("/d /u /c \"set > out.tmp & move /y out.tmp out.txt > nul\"",
            ("CORECLR_ENABLE_PROFILING", "1"), ("CORECLR_PROFILER", "{0}"), ("CORECLR_PROFILER_PATH", @"C:\evil.dll"), ("coreclr_profiler_path_64", "x"),
            ("DOTNET_DiagnosticPorts", "evil"), ("DoTnEt_EnableEventPipe", "1"), ("COMPlus_GCName", "evil.dll"), ("COREHOST_TRACEFILE", @"C:\evil.txt"),
            ("COR_PROFILER", "{0}"), ("WEBVIEW2_BROWSER_EXECUTABLE_FOLDER", @"C:\evil"), ("Something_nobody_thought_of", "evil"), ("Path", @"C:\evil"),
            ("ProgramData", @"C:\evil"), ("PUBLIC", @"C:\evil"), ("USERPROFILE", @"C:\evil"), ("SystemRoot", @"C:\evil"), ("windir", @"C:\evil"), ("SystemDrive", "X:"), ("ComSpec", @"C:\evil\cmd.exe"), ("USERNAME", "Имя = да"));
        var got = Written().Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('=', 2)).ToDictionary(v => v[0], v => v[^1], StringComparer.OrdinalIgnoreCase);
        // cmd adds PROMPT and PATHEXT itself
        string[] known = ["HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY", "COMPUTERNAME", "LOGONSERVER", "NUMBER_OF_PROCESSORS", "OS", "PROCESSOR_ARCHITECTURE", "PROCESSOR_IDENTIFIER", "PROCESSOR_LEVEL",
            "PROCESSOR_REVISION", "SESSIONNAME", "TEMP", "TMP", "USERDOMAIN", "USERDOMAIN_ROAMINGPROFILE", "USERNAME",
            "SystemRoot", "windir", "SystemDrive", "ComSpec", "Path", "AKUMA_LAUNCHED", "PROMPT", "PATHEXT"];
        Assert.Empty(got.Keys.Except(known, StringComparer.OrdinalIgnoreCase));
        Assert.DoesNotContain(got.Values, v => v.Contains("evil"));
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.Equal(windows, got["SystemRoot"], ignoreCase: true);
        Assert.Equal(windows, got["windir"], ignoreCase: true);
        Assert.Equal(windows[..2], got["SystemDrive"], ignoreCase: true);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "cmd.exe"), got["ComSpec"], ignoreCase: true);
        Assert.Equal("Имя = да", got["USERNAME"]); // an allowed one arrives as it is
        Assert.Equal("1", got["AKUMA_LAUNCHED"]); // without it, a program without rights would start the launcher again and again
        Assert.Equal(Environment.GetEnvironmentVariable("TEMP"), got["TEMP"]);
    }

    [Fact]
    public void Arguments_arrive_as_they_were_typed()
    {
        if (_built is null) return;
        File.WriteAllText(Path.Combine(_root, "app", "show.cmd"), "@echo !cmdcmdline!>out.tmp\r\n@move /y out.tmp out.txt >nul\r\n");
        Run("/d /u /v:on /c .\\show.cmd --tray \"два слова\"");
        string line = Written().Trim();
        Assert.Equal($"\"{Path.Combine(_root, "app", "Akuma.exe")}\" /d /u /v:on /c .\\show.cmd --tray \"два слова\"", line);
    }

    [Fact]
    public void Uninstall_is_waited_for_and_its_result_passed_on()
    {
        if (_built is null) return;
        Assert.Equal(7, Run("/d /c \"exit 7\" --uninstall"));
    }

    [Fact]
    public void Loads_nothing_but_windows_own_libraries()
    {
        if (_built is null) return;
        using var pe = new PEReader(File.OpenRead(_built));
        var table = pe.GetSectionData(pe.PEHeaders.PEHeader!.ImportTableDirectory.RelativeVirtualAddress).GetReader();
        var names = new List<string>();
        for (;;)
        {
            table.ReadInt32(); table.ReadInt32(); table.ReadInt32();
            int name = table.ReadInt32();
            table.ReadInt32();
            if (name == 0) break;
            names.Add(pe.GetSectionData(name).GetReader().ReadSerializedStringOrZero());
        }
        Assert.NotEmpty(names);
        Assert.All(names, n => Assert.Matches("(?i)^(kernel32|user32)\\.dll$|^api-ms-win-", n));
    }
}

static class BlobText
{
    public static string ReadSerializedStringOrZero(this System.Reflection.Metadata.BlobReader reader)
    {
        var text = new StringBuilder();
        for (byte b = reader.ReadByte(); b != 0; b = reader.ReadByte()) text.Append((char)b);
        return text.ToString();
    }
}
