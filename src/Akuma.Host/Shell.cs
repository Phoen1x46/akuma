using System.Diagnostics;

namespace Akuma.Host;

internal static class Shell
{
    /// <summary>
    /// Opens an http(s) link in the default browser WITHOUT administrator rights: Akuma runs elevated, and a browser
    /// started directly from it would be elevated too. explorer.exe hands the link to the user's own shell.
    /// </summary>
    public static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp)) return;
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
            {
                UseShellExecute = false,
            };
            psi.ArgumentList.Add(u.AbsoluteUri);
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
    }
}
