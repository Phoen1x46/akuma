using Microsoft.Win32;

namespace Akuma.Host;

/// <summary>
/// The WebView2 runtime installed for the whole PC. Its library is loaded into Akuma, which has administrator rights, so Akuma names
/// the folder itself: under Program Files, where only administrators can write, and never one found through the user's own settings.
/// </summary>
internal static class WebViewRuntime
{
    private const string Client = @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";

    /// <summary>Null: not installed for the whole PC. A development build without rights leaves the choice to WebView2.</summary>
    public static string? Folder()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "EdgeWebView", "Application");
        // the version Edge finished installing; a folder of the next one may already lie next to it
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var client = machine.OpenSubKey(Client);
        if (client?.GetValue("pv") is string current && Version.TryParse(current, out _) && Works(Path.Combine(root, current))) return Path.Combine(root, current);
        return Directory.Exists(root)
            ? new DirectoryInfo(root).GetDirectories().Where(d => Version.TryParse(d.Name, out _) && Works(d.FullName)).MaxBy(d => Version.Parse(d.Name))?.FullName
            : null;
    }

    public static bool Works(string folder) => File.Exists(Path.Combine(folder, "msedgewebview2.exe"));
}
