using System.Text.Json;
using Akuma.Core.Bridge;

namespace Akuma.Core.Tweaks;

/// <summary>What a tweak's actions were before Akuma first changed them, keyed by <see cref="TweakAction.Key"/>.</summary>
public sealed record JournalEntry(string TweakId, DateTimeOffset At, IReadOnlyDictionary<string, ActionState> Before);

/// <summary>
/// journal.json: saved before every change, so «Откатить» survives a crash or a restart.
/// Written atomically (tmp file, then move); a file that no longer parses is set aside, never overwritten.
/// </summary>
public sealed class Journal
{
    private readonly string _path;
    private readonly Dictionary<string, JournalEntry> _entries = [];

    /// <summary>Where a broken journal was moved to, if it was.</summary>
    public string? BrokenFile { get; }

    /// <summary>The file exists but could not be read (locked by an antivirus…): it is never overwritten, changes are refused.</summary>
    public bool Unreadable { get; }

    public Journal(string path)
    {
        _path = path;
        if (!File.Exists(path)) return;
        string? text = null;
        for (int attempt = 0; text is null; attempt++)
        {
            try { text = File.ReadAllText(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 2) { Unreadable = true; return; }
                Thread.Sleep(200);
            }
        }
        try
        {
            var list = JsonSerializer.Deserialize<List<JournalEntry>>(text, BridgeRouter.Json) ?? [];
            foreach (var e in list.Where(e => e?.TweakId is not null && e.Before is not null && e.Before.Values.All(v => v is not null)))
                _entries[e.TweakId] = e;
        }
        catch (JsonException)
        {
            BrokenFile = Path.Combine(Path.GetDirectoryName(path)!, $"journal.broken-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            try { File.Move(path, BrokenFile, overwrite: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Unreadable = true; } // locked: never overwritten blindly
        }
    }

    // read by the bridge's list methods while a change may be writing: one lock around the dictionary and the file
    public JournalEntry? Get(string tweakId) { lock (_entries) return _entries.GetValueOrDefault(tweakId); }

    public void Put(JournalEntry entry)
    {
        ThrowIfUnreadable();
        lock (_entries)
        {
            _entries[entry.TweakId] = entry;
            Save();
        }
    }

    public void Remove(string tweakId)
    {
        ThrowIfUnreadable();
        lock (_entries) if (_entries.Remove(tweakId)) Save();
    }

    private void ThrowIfUnreadable()
    {
        if (Unreadable) throw new InvalidOperationException("Журнал изменений занят другой программой — перезапусти Akuma");
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_entries.Values, BridgeRouter.Json));
        File.Move(tmp, _path, overwrite: true);
    }
}
