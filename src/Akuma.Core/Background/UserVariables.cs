using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Akuma.Core.Background;

/// <summary>
/// %VAR% as the user's own programs see it. The launcher lets only Windows' own variables into Akuma, so the others — in a start-up
/// command, say — are looked up where Windows keeps them. Akuma only reads the text; it never takes them into its environment.
/// </summary>
public static partial class UserVariables
{
    [GeneratedRegex(@"%([^%\s\\/""]+)%")] // no blanks: a lone «50%» must not take the next variable's sign
    private static partial Regex Variable();

    public static string Expand(string text) => Expand(text, Stored);

    internal static string Expand(string text, Func<string, string?> stored)
    {
        var known = Environment.ExpandEnvironmentVariables(text);
        // twice: a variable may be built from another one; no more, or one that names itself would grow without end
        for (int i = 0; i < 2 && known.Contains('%'); i++) known = Variable().Replace(known, m => stored(m.Groups[1].Value) ?? m.Value);
        return known;
    }

    static string? Stored(string name)
    {
        try
        {
            using var user = Registry.CurrentUser.OpenSubKey("Environment");
            if (user?.GetValue(name) is string own) return own;
            using var machine = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment");
            return machine?.GetValue(name) as string;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }
}
