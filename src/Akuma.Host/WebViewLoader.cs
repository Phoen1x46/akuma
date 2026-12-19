using System.Security.Cryptography;
using Akuma.Core.Drivers;
using Microsoft.Web.WebView2.Core;

namespace Akuma.Host;

/// <summary>
/// Akuma runs elevated. A self-extracted WebView2Loader.dll in %TEMP% or WEBVIEW2_* variables from the user's environment
/// would let an ordinary program put its own code into it, so the loader is written from the exe into an admin-only folder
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
        try
        {
            var dir = Path.Combine(DataFolder.Shared, "bin");
            DownloadFolder.Prepare(dir);
            var path = Path.Combine(dir, "WebView2Loader.dll");
            if (!File.Exists(path) || !SHA256.HashData(File.ReadAllBytes(path)).AsSpan().SequenceEqual(SHA256.HashData(bytes)))
                File.WriteAllBytes(path, bytes);
            CoreWebView2Environment.SetLoaderDllFolderPath(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or SystemException)
        {
            // the protected folder is unavailable (no admin rights, or someone made it first): a fresh folder of our own,
            // so the window still opens
            ErrorLog.Write(ex);
            var dir = Path.Combine(Path.GetTempPath(), "akuma-wv-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "WebView2Loader.dll"), bytes);
            CoreWebView2Environment.SetLoaderDllFolderPath(dir);
        }
    }
}
