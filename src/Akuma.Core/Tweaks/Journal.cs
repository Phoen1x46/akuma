using System.Text.Json;
using Akuma.Core.Bridge;

namespace Akuma.Core.Tweaks;

/// <summary>What a tweak's actions were before Akuma first changed them, keyed by <see cref="TweakAction.Key"/>.</summary>
public sealed record JournalEntry(string TweakId, DateTimeOffset At, IReadOnlyDictionary<string, ActionState> Before);

/// <summary>
/// journal.json: saved before every change, so «Откатить» survives a crash or a restart.
/// Written atomically with the previous version kept as .bak; a file that no longer parses is set aside, never overwritten,
/// and the previous version takes its place: one bad write must not cost the way back of every older change.
/// </summary>
public sealed class Journal
{
    private readonly string _path;
    private readonly Dictionary<string, JournalEntry> _entries = [];

    /// <summary>Where a broken journal was moved to, if nothing could be recovered from the previous version.</summary>
    public string? BrokenFile { get; }

    /// <summary>The file exists but could not be read (locked by an antivirus…): it is never overwritten, changes are refused.</summary>
    public bool Unreadable { get; }

    public Journal(string path)
    {
        _path = path;
        if (!File.Exists(path)) { TryLoad(PreviousText()); return; }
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
        if (TryLoad(text)) return;
        var broken = Path.Combine(Path.GetDirectoryName(path)!, $"journal.broken-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        try { File.Move(path, broken, overwrite: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Unreadable = true; } // locked: never overwritten blindly
        if (!TryLoad(PreviousText())) BrokenFile = broken;
    }

    private string? PreviousText()
    {
        try { return File.Exists(_path + SafeFile.PreviousSuffix) ? File.ReadAllText(_path + SafeFile.PreviousSuffix) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private bool TryLoad(string? text)
    {
        if (text is null) return false;
        try
        {
            var list = JsonSerializer.Deserialize<List<JournalEntry>>(text, BridgeRouter.Json) ?? [];
            foreach (var e in list.Where(e => e?.TweakId is not null && e.Before is not null && e.Before.Values.All(v => v is not null)))
                _entries[e.TweakId] = e;
            return true;
        }
        catch (JsonException) { return false; }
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

    private void Save() => SafeFile.Write(_path, JsonSerializer.Serialize(_entries.Values, BridgeRouter.Json), keepPrevious: true);
}
