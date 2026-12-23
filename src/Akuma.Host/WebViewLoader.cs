using System.Security.Cryptography;
using Microsoft.Web.WebView2.Core;

namespace Akuma.Host;

/// <summary>
/// Akuma runs elevated. A self-extracted WebView2Loader.dll in %TEMP% or WEBVIEW2_* variables from the user's environment
/// would let an ordinary program put its own code into it, so the loader is written from the exe into Program Files
/// (and checked against the embedded copy), and the variables are dropped before WebView2 starts.
/// </summary>
internal static class WebViewLoader
{
    public static void Prepare()
    {
        foreach (var name in Environment.GetEnvironmentVariables().Keys.Cast<string>())
            if (name.StartsWith("WEBVIEW2_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("COREWEBVIEW2_", StringComparison.OrdinalIgnoreCase))
                Environment.SetEnvironmentVariable(name, null);

        using var res = typeof(WebViewLoader).Assembly.GetManifestResourceStream("WebView2Loader.dll");
        if (res is null) return; // a development build
        var bytes = new byte[res.Length];
        res.ReadExactly(bytes);
        // a folder per version of the loader: the one an older Akuma still holds open is never written over
        string version = "webview2-" + Convert.ToHexString(SHA256.HashData(bytes))[..12].ToLowerInvariant();
        try { Load(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Akuma", "tools", version), bytes); }
        // only without administrator rights: an elevated Akuma must never load code from a folder others can write to
        catch (Exception ex) when (!Environment.IsPrivilegedProcess && ex is (IOException or UnauthorizedAccessException))
        {
            Load(Path.Combine(Path.GetTempPath(), "akuma-wv-" + Guid.NewGuid().ToString("N")), bytes);
        }
    }

    private static void Load(string dir, byte[] bytes)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "WebView2Loader.dll");
        if (!File.Exists(path) || !SHA256.HashData(File.ReadAllBytes(path)).AsSpan().SequenceEqual(SHA256.HashData(bytes)))
            File.WriteAllBytes(path, bytes);
        CoreWebView2Environment.SetLoaderDllFolderPath(dir);
    }
}
