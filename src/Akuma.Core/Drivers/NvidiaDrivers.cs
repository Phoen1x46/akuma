using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Akuma.Core.Drivers;

public sealed record NvidiaCheck(NvidiaDriver? Latest, string? Error);

/// <summary>
/// The newest Game Ready driver from NVIDIA's own driver search (the same service its site uses) and its download.
/// Only https from download.nvidia.com is ever downloaded.
/// </summary>
public static partial class NvidiaDrivers
{
    const string ProductsUrl = "https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=3";
    const string ProductsFile = "nvidia-products.xml";
    static readonly TimeSpan ProductsFresh = TimeSpan.FromDays(7);

    [GeneratedRegex(@"<LookupValue ParentID=""(\d+)"">\s*<Name>([^<]*)</Name>\s*<Value>(\d+)</Value>")]
    private static partial Regex Product();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    static string Plain(string name)
    {
        var n = Spaces().Replace(WebUtility.HtmlDecode(name).Trim(), " ").ToLowerInvariant();
        return n.StartsWith("nvidia ") ? n[7..] : n;
    }

    /// <summary>(series, product) ids of the card in NVIDIA's list; «NVIDIA » in front and extra spaces do not matter.</summary>
    public static (int Psid, int Pfid)? FindProduct(string xml, string gpuName)
    {
        var want = Plain(gpuName);
        if (want.Length == 0) return null;
        foreach (Match m in Product().Matches(xml))
            if (Plain(m.Groups[2].Value) == want) return (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[3].Value));
        return null;
    }

    public static int OsId(int build) => build >= 22000 ? 135 : 57; // «Windows 11», «Windows 10 64-bit»

    public static string LookupUrl(int psid, int pfid, int os) =>
        "https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=DriverManualLookup"
        + $"&psid={psid}&pfid={pfid}&osID={os}&languageCode=1033&beta=0&isWHQL=1&dltype=-1&dch=1&upCRD=0&qnf=0&sort1=0&numberOfResults=1";

    /// <summary>The first driver in the answer; null when the answer is not what NVIDIA usually sends.</summary>
    public static NvidiaDriver? ParseLookup(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "Success") != "1") return null;
            if (!root.TryGetProperty("IDS", out var ids) || ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() == 0) return null;
            if (!ids[0].TryGetProperty("downloadInfo", out var info) || info.ValueKind != JsonValueKind.Object) return null;
            var version = Text(info, "Version");
            var url = Text(info, "DownloadURL");
            if (string.IsNullOrEmpty(version) || string.IsNullOrEmpty(url)) return null;
            DateTime? date = DateTime.TryParseExact(Text(info, "ReleaseDateTime"), "ddd MMM dd, yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var d) ? d : null;
            return new(version, date, url, Text(info, "DownloadURLFileSize"), Text(info, "DetailsURL"));
        }
        catch (JsonException) { return null; }
    }

    static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? WebUtility.UrlDecode(v.GetString()) : null;

    public static bool IsOfficialUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && (u.Host.Equals("download.nvidia.com", StringComparison.OrdinalIgnoreCase)
            || u.Host.EndsWith(".download.nvidia.com", StringComparison.OrdinalIgnoreCase));

    public static async Task<NvidiaCheck> CheckAsync(string gpuName, int build, HttpClient http, string cacheDir, CancellationToken ct)
    {
        string? xml;
        try { xml = await ProductsAsync(http, cacheDir, ct); }
        catch (Exception ex) when (Offline(ex)) { return new(null, "Нет связи с сервером NVIDIA"); }
        if (xml is null) return new(null, "Сервер NVIDIA ответил непонятно");
        if (FindProduct(xml, gpuName) is not { } p) return new(null, "Модель не найдена в справочнике NVIDIA");

        string json;
        try { json = await http.GetStringAsync(LookupUrl(p.Psid, p.Pfid, OsId(build)), ct); }
        catch (Exception ex) when (Offline(ex)) { return new(null, "Нет связи с сервером NVIDIA"); }
        return ParseLookup(json) is { } d ? new(d, null) : new(null, "Сервер NVIDIA ответил непонятно");
    }

    static bool Offline(Exception ex) => ex is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException;

    /// <summary>NVIDIA's product list, kept for a week; an old copy is used when NVIDIA does not answer.</summary>
    static async Task<string?> ProductsAsync(HttpClient http, string cacheDir, CancellationToken ct)
    {
        var file = Path.Combine(cacheDir, ProductsFile);
        var cached = File.Exists(file) ? await File.ReadAllTextAsync(file, ct) : null;
        if (cached is not null && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < ProductsFresh) return cached;
        string fresh;
        try { fresh = await http.GetStringAsync(ProductsUrl, ct); }
        catch (Exception ex) when (Offline(ex) && cached is not null) { return cached; }
        if (!fresh.Contains("<LookupValue")) return cached;
        Directory.CreateDirectory(cacheDir);
        await File.WriteAllTextAsync(file, fresh, ct);
        return fresh;
    }

    sealed class Refused(string message) : InvalidOperationException(message);

    /// <summary>
    /// Downloads the installer into <paramref name="dir"/>; everything else there is removed first (spec 7.5: old installers are not kept).
    /// Refused before any network for anything but https from download.nvidia.com, and refused when a redirect ends anywhere else.
    /// Stops when no data arrives for <paramref name="idle"/> (default 60 s). Errors come in Russian; a half-done file is removed.
    /// </summary>
    public static async Task<string> DownloadAsync(NvidiaDriver d, string dir, HttpClient http, IProgress<int> percent, CancellationToken ct,
        TimeSpan? idle = null)
    {
        if (!IsOfficialUrl(d.Url)) throw new InvalidOperationException("Адрес загрузки не с сервера NVIDIA — загрузка отменена");
        Directory.CreateDirectory(dir);
        foreach (var old in Directory.EnumerateFiles(dir))
        {
            try { File.Delete(old); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException("Установщик NVIDIA ещё работает — дождись, пока он закроется", ex);
            }
        }

        var name = Path.GetFileName(new Uri(d.Url).AbsolutePath);
        if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            name = $"nvidia-{d.Version}.exe";
        var path = Path.Combine(dir, name);
        var part = path + ".part";
        var wait = idle ?? TimeSpan.FromSeconds(60);
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            quiet.CancelAfter(wait);
            using (var response = await http.GetAsync(d.Url, HttpCompletionOption.ResponseHeadersRead, quiet.Token))
            {
                if (response.RequestMessage?.RequestUri is { } landed && !IsOfficialUrl(landed.ToString()))
                    throw new Refused("Сервер NVIDIA перенаправил загрузку на чужой адрес — загрузка отменена");
                if (!response.IsSuccessStatusCode)
                    throw new Refused($"Сервер NVIDIA не отдал файл (код {(int)response.StatusCode})");
                long? total = response.Content.Headers.ContentLength;
                await using var source = await response.Content.ReadAsStreamAsync(quiet.Token);
                await using var target = File.Create(part);
                var buffer = new byte[1 << 16];
                long done = 0;
                int last = -1, read;
                while (true)
                {
                    quiet.CancelAfter(wait); // the clock restarts with every piece that arrives
                    if ((read = await source.ReadAsync(buffer, quiet.Token)) <= 0) break;
                    await target.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    int p = total is > 0 ? (int)(done * 100 / total.Value) : 0;
                    if (p != last) percent.Report(last = p);
                }
            }
            File.Move(part, path, overwrite: true);
        }
        catch (Exception ex)
        {
            File.Delete(part);
            throw ex switch
            {
                Refused => new InvalidOperationException(ex.Message),
                OperationCanceledException when ct.IsCancellationRequested => new InvalidOperationException("Загрузка отменена", ex),
                OperationCanceledException => new InvalidOperationException("Загрузка остановилась: сервер NVIDIA не отвечает", ex),
                HttpRequestException or InvalidOperationException => new InvalidOperationException("Нет связи с сервером NVIDIA", ex),
                IOException or UnauthorizedAccessException => new InvalidOperationException("Не удалось сохранить установщик на диск", ex),
                _ => ex,
            };
        }
        percent.Report(100);
        return path;
    }
}
