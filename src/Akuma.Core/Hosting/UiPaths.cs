namespace Akuma.Core.Hosting;

/// <summary>Maps https://akuma.local/... URLs to embedded UI resources and guards navigation.</summary>
public static class UiPaths
{
    public const string Origin = "https://akuma.local/";

    public static bool IsAppUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u)
        && u.Scheme == Uri.UriSchemeHttps
        && string.Equals(u.Host, "akuma.local", StringComparison.OrdinalIgnoreCase)
        && u.IsDefaultPort;

    /// <summary>Returns "ui/relative/path" or null for foreign hosts and path traversal.</summary>
    public static string? ToResource(string url)
    {
        if (!IsAppUrl(url)) return null;
        // check the raw (pre-normalization) path for traversal, including encoded forms
        var raw = url[Origin.Length..];
        var cut = raw.IndexOfAny(['?', '#']);
        if (cut >= 0) raw = raw[..cut];
        var path = Uri.UnescapeDataString(raw).Replace('\\', '/');
        if (path.Split('/').Any(seg => seg == ".." || seg == ".")) return null;
        if (path.Length == 0) path = "index.html";
        return "ui/" + path;
    }

    public static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".js" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".woff2" => "font/woff2",
        ".woff" => "font/woff",
        ".png" => "image/png",
        ".json" => "application/json",
        _ => "application/octet-stream",
    };
}
