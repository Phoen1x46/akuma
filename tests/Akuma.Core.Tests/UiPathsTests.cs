using Akuma.Core.Hosting;

namespace Akuma.Core.Tests;

public class UiPathsTests
{
    [Theory]
    [InlineData("https://akuma.local/", "ui/index.html")]
    [InlineData("https://akuma.local/index.html", "ui/index.html")]
    [InlineData("https://akuma.local/assets/index-abc.js?v=1", "ui/assets/index-abc.js")]
    [InlineData("https://akuma.local/assets/oswald%20700.woff2#x", "ui/assets/oswald 700.woff2")]
    public void ToResource_maps_urls_to_embedded_names(string url, string expected) =>
        Assert.Equal(expected, UiPaths.ToResource(url));

    [Theory]
    [InlineData("https://akuma.local/../secret.txt")]
    [InlineData("https://akuma.local/assets/..%2F..%2Fsecret")]
    [InlineData("https://example.com/index.html")]
    public void ToResource_rejects_traversal_and_foreign_hosts(string url) =>
        Assert.Null(UiPaths.ToResource(url));

    [Theory]
    [InlineData("a.html", "text/html; charset=utf-8")]
    [InlineData("a.js", "text/javascript; charset=utf-8")]
    [InlineData("a.css", "text/css; charset=utf-8")]
    [InlineData("a.svg", "image/svg+xml")]
    [InlineData("a.woff2", "font/woff2")]
    [InlineData("a.woff", "font/woff")]
    [InlineData("a.png", "image/png")]
    [InlineData("a.json", "application/json")]
    [InlineData("a.bin", "application/octet-stream")]
    public void ContentType_by_extension(string path, string expected) =>
        Assert.Equal(expected, UiPaths.ContentType(path));

    [Theory]
    [InlineData("https://akuma.local/index.html", true)]
    [InlineData("https://akuma.local/", true)]
    [InlineData("https://example.com/", false)]
    [InlineData("https://akuma.local.evil.com/", false)]
    [InlineData("http://akuma.local/", false)]
    [InlineData("file:///C:/Windows/win.ini", false)]
    public void IsAppUrl(string url, bool expected) =>
        Assert.Equal(expected, UiPaths.IsAppUrl(url));
}
