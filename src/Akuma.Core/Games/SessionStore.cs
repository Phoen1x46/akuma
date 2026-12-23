using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Akuma.Core.Games;

public sealed record SessionHeader(
    string Id, string Game, DateTimeOffset Start, double Seconds, double AvgFps, double Low1Fps,
    int Smoothness, string Rank, string Source);

/// <summary>Сессии — по одному JSON на сессию в папке (по умолчанию %LOCALAPPDATA%\Akuma\sessions).</summary>
public sealed partial class SessionStore(string folder)
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex IdPattern();

    public void Save(SessionRecord r)
    {
        Directory.CreateDirectory(folder);
        string path = PathOf(r.Id) ?? throw new ArgumentException("Bad session id", nameof(r));
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(r, Json));
        File.Move(tmp, path, overwrite: true);
    }

    // Skip charts, dips and sensor arrays while listing a large collection.
    private sealed record Brief(string Id, string Game, string Exe, DateTimeOffset Start, string Source, Stats Summary,
        [property: JsonConverter(typeof(ArrayMarker))] bool Fps, string? ExePath = null);
    private sealed class ArrayMarker : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            bool array = reader.TokenType == JsonTokenType.StartArray;
            reader.Skip();
            return array;
        }

        public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
    private sealed record Stats(double Seconds, double AvgFps, double Low1Fps, int Smoothness, string Rank);

    private static Brief? ReadBrief(string file)
    {
        try
        {
            // the whole file at once: from a stream it comes in 16 KB parts, and Utf8JsonReader.Skip refuses to work on a part
            var r = JsonSerializer.Deserialize<Brief>(File.ReadAllBytes(file), Json);
            return r is { Id: not null, Game: not null, Summary.Rank: not null, Fps: true } &&
                r.Id == Path.GetFileNameWithoutExtension(file) && IdPattern().IsMatch(r.Id)
                ? r with { Game = GameDetector.DisplayName(r.Game, r.Exe) } : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    public IReadOnlyList<SessionHeader> List()
    {
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*.json")
            .Select(ReadBrief)
            .OfType<Brief>()
            .Select(r => new SessionHeader(r.Id, r.Game, r.Start, r.Summary.Seconds, r.Summary.AvgFps,
                r.Summary.Low1Fps, r.Summary.Smoothness, r.Summary.Rank, r.Source))
            .OrderByDescending(h => h.Start)
            .ToList();
    }

    /// <summary>The games played with Akuma (game, exe, where the exe lies), each exe once, the last played first.</summary>
    public IReadOnlyList<(string Game, string Exe, string? Path)> Games()
    {
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*.json")
            .Select(ReadBrief)
            .OfType<Brief>()
            .Where(r => !string.IsNullOrWhiteSpace(r.Exe))
            .OrderByDescending(r => r.Start)
            .DistinctBy(r => r.Exe.ToLowerInvariant())
            .Select(r => (r.Game, r.Exe, r.ExePath))
            .ToList();
    }

    public SessionRecord? Get(string id) => PathOf(id) is { } path ? Read(path) : null;

    public bool Delete(string id)
    {
        if (PathOf(id) is not { } path || !File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    string? PathOf(string id) =>
        string.IsNullOrEmpty(id) || !IdPattern().IsMatch(id) ? null : Path.Combine(folder, id + ".json");

    static SessionRecord? Read(string path)
    {
        try
        {
            var r = JsonSerializer.Deserialize<SessionRecord>(File.ReadAllText(path), Json);
            return r is { Id: not null, Game: not null, Summary.Rank: not null, Fps: not null } ? r with { Game = GameDetector.DisplayName(r.Game, r.Exe) } : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }
}
