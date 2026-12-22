using System.Text.Json;

namespace Akuma.Core.Setup;

/// <summary>Asks GitHub for the number of the latest Akuma release. Nothing is downloaded or installed: the user opens the page.</summary>
public static class UpdateCheck
{
    public const string ReleasesPage = "https://github.com/Phoen1x46/akuma/releases";
    // not releases/latest: Akuma's releases are marked as pre-releases, and that address skips them
    const string Api = "https://api.github.com/repos/Phoen1x46/akuma/releases?per_page=10";

    /// <summary>The highest version in GitHub's list of releases ("tag_name": "v0.9.7"); null when there is none.</summary>
    public static Version? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
        Version? best = null;
        foreach (var release in doc.RootElement.EnumerateArray())
            if (release.TryGetProperty("tag_name", out var tag) && tag.ValueKind == JsonValueKind.String
                && Version.TryParse(tag.GetString()!.TrimStart('v', 'V'), out var v) && (best is null || Three(v) > best)) best = Three(v);
        return best;
    }

    public static bool IsNewer(Version latest, Version current) => Three(latest) > Three(current);

    public static async Task<Version?> LatestAsync(HttpClient http, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Api);
        request.Headers.UserAgent.ParseAdd("Akuma"); // GitHub refuses requests without a name; nothing about the PC is sent
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(ct));
    }

    static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
