namespace Akuma.Core.Background;

public static class CommandLine
{
    /// <summary>The program a command line starts: «"C:\a b\x.exe" -s» → C:\a b\x.exe; null when there is no .exe in it.</summary>
    public static string? ExePath(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        var c = Environment.ExpandEnvironmentVariables(command.Trim());
        if (c.StartsWith('"'))
        {
            int close = c.IndexOf('"', 1);
            var quoted = close > 0 ? c[1..close] : c[1..];
            return quoted.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? quoted : null;
        }
        int exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe < 0 ? null : c[..(exe + 4)];
    }
}
