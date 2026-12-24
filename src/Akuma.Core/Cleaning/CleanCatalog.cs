namespace Akuma.Core.Cleaning;

public sealed record CleanPaths(string Windows, string LocalAppData, string ProgramData, string Temp)
{
    public static CleanPaths Current() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        Path.GetTempPath());
}

/// <summary>What Akuma cleans. Temporary files and the update cache keep the last day: something may still be using them.</summary>
public static class CleanCatalog
{
    static readonly TimeSpan Day = TimeSpan.FromHours(24);

    /// <summary>TEMP set to the profile, a drive or Downloads by mistake must not be emptied: only a folder named Temp/Tmp is.</summary>
    static bool IsTempFolder(string path) =>
        Path.GetFileName(path.TrimEnd('\\', '/')) is { } name
        && (name.Equals("Temp", StringComparison.OrdinalIgnoreCase) || name.Equals("Tmp", StringComparison.OrdinalIgnoreCase));

    static bool Inside(string path, string folder) => folder.Length > 0 && path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<CleanTarget> For(CleanPaths p)
    {
        string W(string s) => Path.Combine(p.Windows, s);
        string L(string s) => Path.Combine(p.LocalAppData, s);
        string P(string s) => Path.Combine(p.ProgramData, s);
        string[] bases = [p.Windows, p.LocalAppData, p.ProgramData];
        return
        [
            new("temp", IsTempFolder(p.Temp) && !Inside(p.Temp, p.Windows) && !Inside(p.Temp, p.ProgramData) ? [p.Temp] : [], Day, false, bases),
            new("wintemp", [W("Temp")], Day, true, bases),
            new("shaders",
            [
                L(@"NVIDIA\DXCache"), L(@"NVIDIA\GLCache"), P(@"NVIDIA Corporation\NV_Cache"), L("D3DSCache"),
                L(@"AMD\DxCache"), L(@"AMD\DxcCache"), L(@"AMD\VkCache"), L(@"Intel\ShaderCache"),
            ], TimeSpan.Zero, false, bases),
            new("updates", [W(@"SoftwareDistribution\Download")], Day, true, bases),
            new("dumps", [W("Minidump"), W("MEMORY.DMP"), L("CrashDumps")], TimeSpan.Zero, true, bases),
            new("reports", [P(@"Microsoft\Windows\WER\ReportArchive"), P(@"Microsoft\Windows\WER\ReportQueue")], TimeSpan.Zero, true, bases),
        ];
    }
}
