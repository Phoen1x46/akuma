using System.Text.Json;

namespace Akuma.Core.Nvidia;

/// <summary>A card of the «Понятный» mode. Source: profile (set by the user), nvidia (NVIDIA's own value for this game), global, default.</summary>
public sealed record NvItemView(
    string Key, string Group, string Title, string What, string[] Choices, int Current, string CurrentText, string Source, bool CanRevert);

/// <summary>A row of the «Полный» mode. Only DWORD settings are editable.</summary>
public sealed record NvFullRow(
    uint Id, string IdText, string Title, string Name, string Type, string Value, string Source, bool Editable, bool CanRevert);

/// <summary>
/// Changes NVIDIA profiles with a way back: a backup of the whole database before the first change of a session,
/// and a journal of the value each setting had before Akuma first touched it.
/// </summary>
public sealed class NvidiaProfiles
{
    /// <summary>Value/Predefined: what the profile had before Akuma (null = not set there). Written: what Akuma left, null = unknown;
    /// Cleared: Akuma left no own value there («По умолчанию»).</summary>
    sealed record Entry(string Profile, uint Id, uint? Value, bool Predefined, string? Backup, uint? Written = null, bool Cleared = false);

    readonly IDrs _drs;
    readonly string _journalPath, _backupDir;
    readonly Func<DateTime> _now;
    readonly object _gate = new();
    readonly List<Entry> _journal;
    bool _backedUp;

    public string? LastBackup { get; private set; }

    /// <summary>The journal file could not be read: it is kept as nvidia-journal.json.broken, earlier changes cannot be reverted one by one.</summary>
    public bool JournalBroken { get; }

    public NvidiaProfiles(IDrs drs, string journalPath, string backupDir, Func<DateTime> now)
    {
        (_drs, _journalPath, _backupDir, _now) = (drs, journalPath, backupDir, now);
        (_journal, JournalBroken) = LoadJournal();
        LastBackup = Directory.Exists(backupDir)
            ? new DirectoryInfo(backupDir).GetFiles("nvidia-*.txt").OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.Name).LastOrDefault()?.FullName
            : null;
    }

    public uint[] IdsOf(string key) => Item(key).Ids;

    static NvItem Item(string key) =>
        NvidiaCatalog.Items.FirstOrDefault(i => i.Key == key) ?? throw new InvalidOperationException("Нет такой настройки");

    bool IsGlobal(string profile) => profile == _drs.GlobalProfile();

    Entry? Journaled(string profile, uint id) => _journal.Find(e => e.Profile == profile && e.Id == id);

    (uint? Value, bool Predefined)? Own(string profile, uint id) =>
        _drs.Get(profile, id) is { Location: DrsLocation.Current } s ? (s.Value, s.CurrentPredefined) : null;

    /// <summary>«Откатить» only while the setting still holds what Akuma left: a newer change made elsewhere is not overwritten.</summary>
    bool Revertable(string profile, uint id) =>
        Journaled(profile, id) is { } e && (e.Cleared ? Own(profile, id) is null : e.Written is not { } w || Own(profile, id)?.Value == w);

    static string SourceOf(DrsSetting? s) => s?.Location switch
    {
        DrsLocation.Current => s.CurrentPredefined ? "nvidia" : "profile",
        DrsLocation.Global or DrsLocation.Base => "global",
        _ => "default",
    };

    static readonly string[] Rank = ["profile", "nvidia", "global", "default"];

    public IReadOnlyList<NvItemView> Friendly(string profile)
    {
        lock (_gate)
        {
            bool global = IsGlobal(profile);
            var views = new List<NvItemView>();
            foreach (var item in NvidiaCatalog.Items.Where(i => global || !i.GlobalOnly))
            {
                var now = item.Ids.ToDictionary(id => id, id => _drs.Get(profile, id));
                uint? ValueOf(uint id) => now[id]?.Value ?? _drs.DefaultValue(id);
                int current = Array.FindIndex(item.Choices,
                    c => c.Writes.Where(w => c.Match is null || c.Match.Contains(w.Id)).All(w => ValueOf(w.Id) == w.Value));
                var first = ValueOf(item.Ids[0]);
                string text = current >= 0 ? item.Choices[current].Label
                    : first is { } v ? $"Своё значение (0x{v:X8})" : "Не задано";
                string source = now.Values.Select(SourceOf).MinBy(s => Array.IndexOf(Rank, s))!;
                views.Add(new(item.Key, item.Group, item.Title, item.What, item.Choices.Select(c => c.Label).ToArray(), current, text,
                    source, item.Ids.Any(id => Revertable(profile, id))));
            }
            return views;
        }
    }

    public IReadOnlyList<NvFullRow> Full(string profile)
    {
        lock (_gate)
        {
            var own = _drs.Settings(profile);
            var rows = own.Select(s => Row(profile, s.Id, s.Name, s, SourceOf(s))).ToList();
            var seen = own.Select(s => s.Id).ToHashSet();
            foreach (var (id, name) in _drs.Available())
            {
                if (!seen.Add(id)) continue;
                if (_drs.Get(profile, id) is { } inherited) rows.Add(Row(profile, id, name, inherited, SourceOf(inherited)));
                else if (_drs.DefaultValue(id) is { } d)
                    rows.Add(Row(profile, id, name, new(id, name, DrsType.Dword, DrsLocation.Default, false, d, null, null), "default"));
            }
            return rows.OrderBy(r => r.Source is "profile" or "nvidia" ? 0 : 1).ThenBy(r => r.Title == r.IdText ? 1 : 0)
                .ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    NvFullRow Row(string profile, uint id, string name, DrsSetting s, string source)
    {
        string idText = $"0x{id:X8}";
        string title = NvidiaCatalog.TitleOf(id) ?? (string.IsNullOrWhiteSpace(name) ? idText : name);
        string value = s.Type == DrsType.Dword && s.Value is { } v ? $"0x{v:X8} ({v})" : s.Text ?? "";
        return new(id, idText, title, name, s.Type.ToString().ToUpperInvariant(), value, source, s.Type == DrsType.Dword,
            Revertable(profile, id));
    }

    /// <summary>Applies a choice of a card. Returns the backup's path when this change made one.</summary>
    public string? Choose(string profile, string key, int choice)
    {
        lock (_gate)
        {
            var item = Item(key);
            if (choice < 0 || choice >= item.Choices.Length) throw new InvalidOperationException("Нет такого варианта");
            if (item.GlobalOnly && !IsGlobal(profile)) throw new InvalidOperationException("Эта настройка есть только в глобальном профиле");
            return Write(profile, item.Choices[choice].Writes);
        }
    }

    public string? SetRaw(string profile, uint id, uint value)
    {
        lock (_gate)
        {
            // a DWORD the profile has, or one the driver knows a DWORD default for; strings and binary data are only shown
            bool dword = _drs.Get(profile, id) is { } s ? s.Type == DrsType.Dword : _drs.DefaultValue(id) is not null;
            if (!dword) throw new InvalidOperationException("Эту настройку можно только смотреть");
            return Write(profile, [(id, value)]);
        }
    }

    string? Write(string profile, (uint Id, uint Value)[] writes)
    {
        var backup = Backup();
        var before = writes.ToDictionary(w => w.Id, w => Own(profile, w.Id));
        var kept = _journal.ToList();
        foreach (var (id, value) in writes)
        {
            var e = Journaled(profile, id);
            _journal.Remove(e!);
            var prior = before[id];
            _journal.Add(e is null ? new(profile, id, prior?.Value, prior?.Predefined ?? false, LastBackup, value) : e with { Written = value, Cleared = false });
        }
        SaveJournal(); // the old value is kept before anything changes
        var done = new List<uint>();
        try
        {
            foreach (var (id, value) in writes)
            {
                _drs.Set(profile, id, value);
                done.Add(id);
            }
            _drs.Save();
        }
        catch
        {
            foreach (var id in done)
                try { PutBack(profile, id, before[id]); } catch { /* the original error is the one to show */ }
            _journal.Clear();
            _journal.AddRange(kept);
            SaveJournal();
            throw;
        }
        return backup;
    }

    void PutBack(string profile, uint id, (uint? Value, bool Predefined)? prior)
    {
        if (prior is null) _drs.Delete(profile, id);
        else if (prior.Value.Predefined) _drs.RestoreDefault(profile, id);
        else if (prior.Value.Value is { } v) _drs.Set(profile, id, v);
    }

    static (uint? Value, bool Predefined)? PriorOf(Entry e) => e.Value is null && !e.Predefined ? null : (e.Value, e.Predefined);

    /// <summary>Puts back the values these settings had before Akuma first changed them.</summary>
    public void Revert(string profile, uint[] ids)
    {
        lock (_gate)
        {
            var entries = ids.Select(id => Journaled(profile, id)).OfType<Entry>().ToList();
            if (entries.Count == 0) return;
            var live = entries.Where(e => Revertable(profile, e.Id)).ToList();
            if (live.Count > 0)
            {
                Backup();
                foreach (var e in live) PutBack(profile, e.Id, PriorOf(e));
                _drs.Save();
            }
            _journal.RemoveAll(entries.Contains); // changed elsewhere since: nothing of Akuma's is left to revert
            SaveJournal();
        }
    }

    /// <summary>NVIDIA's own value (or none) for these settings. The value they had is journaled first, so «Откатить» can bring it back.</summary>
    public void Default(string profile, uint[] ids)
    {
        lock (_gate)
        {
            Backup();
            var kept = _journal.ToList();
            foreach (var id in ids)
                if (Journaled(profile, id) is null && Own(profile, id) is { } own)
                    _journal.Add(new(profile, id, own.Value, own.Predefined, LastBackup));
            SaveJournal();
            try
            {
                foreach (var id in ids) _drs.RestoreDefault(profile, id);
                _drs.Save();
            }
            catch
            {
                _journal.Clear();
                _journal.AddRange(kept);
                SaveJournal();
                throw;
            }
            foreach (var id in ids)
            {
                if (Journaled(profile, id) is not { } e) continue;
                var after = Own(profile, id);
                _journal.Remove(e);
                if (PriorOf(e) != after) _journal.Add(e with { Written = after?.Value, Cleared = after is null }); // nothing to go back to when it already is the old value
            }
            SaveJournal();
        }
    }

    /// <summary>
    /// The profile the driver uses for this game. By its full path when known: 171 exe names (nfs.exe, hl2.exe) belong to several
    /// games in the driver's list, and hundreds more (wow.exe) are found only together with their folder.
    /// </summary>
    public string? ProfileOf(string exe, string? path) => _drs.FindByExe(string.IsNullOrEmpty(path) ? exe : path.Replace('\\', '/'));

    /// <summary>The profile of this game; one named after the game is made when the driver has none.</summary>
    public string CreateGameProfile(string game, string exe, string? path = null)
    {
        lock (_gate)
        {
            if (ProfileOf(exe, path) is { } existing) return existing;
            string name = game;
            for (int n = 1; _drs.Find(name) is not null; n++) name = n == 1 ? $"{game} (Akuma)" : $"{game} (Akuma {n})";
            Backup();
            _drs.CreateProfile(name, exe);
            _drs.Save();
            return name;
        }
    }

    /// <summary>
    /// «Вернуть как было»: loads the last backup into the driver. The settings as they are now are saved first,
    /// and that copy becomes the last backup — so the next «Вернуть как было» undoes this one.
    /// </summary>
    public string RestoreBackup()
    {
        lock (_gate)
        {
            var target = LastBackup is { } b && File.Exists(b) ? b : throw new InvalidOperationException("Резервной копии ещё нет");
            string undo = NewBackupPath();
            _drs.SaveToFile(undo);
            File.WriteAllText(JournalOf(undo), JsonSerializer.Serialize(_journal));
            _drs.LoadFromFile(target);
            _drs.Save();
            _backedUp = false; // the next change starts from the state restored here, so it needs a backup of its own
            LastBackup = undo;
            // the way back of every setting returns together with the settings; backups made before 0.9.6 have no journal
            if (ReadEntries(JournalOf(target)) is { } then) { _journal.Clear(); _journal.AddRange(then); }
            else _journal.RemoveAll(e => e.Backup == target);
            SaveJournal();
            return undo;
        }
    }

    string NewBackupPath()
    {
        Directory.CreateDirectory(_backupDir);
        string name = $"nvidia-{_now():yyyyMMdd-HHmmss}";
        string path = Path.Combine(_backupDir, name + ".txt");
        for (int n = 2; File.Exists(path); n++) path = Path.Combine(_backupDir, $"{name}-{n}.txt");
        return path;
    }

    string? Backup()
    {
        if (_backedUp) return null;
        string path = NewBackupPath();
        _drs.SaveToFile(path);
        File.WriteAllText(JournalOf(path), JsonSerializer.Serialize(_journal));
        _backedUp = true;
        return LastBackup = path;
    }

    /// <summary>The journal as it was when this backup was made, kept next to it.</summary>
    static string JournalOf(string backup) => Path.ChangeExtension(backup, ".journal.json");

    static List<Entry>? ReadEntries(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(path)) : null; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    (List<Entry>, bool Broken) LoadJournal()
    {
        if (!File.Exists(_journalPath)) return ([], false);
        try { return (JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(_journalPath)) ?? [], false); }
        catch (JsonException)
        {
            File.Move(_journalPath, _journalPath + ".broken", true); // kept for a person to look at, never overwritten by an empty journal
            return ReadEntries(_journalPath + SafeFile.PreviousSuffix) is { } previous ? (previous, false) : ([], true);
        }
    }

    void SaveJournal() => SafeFile.Write(_journalPath, JsonSerializer.Serialize(_journal), keepPrevious: true);
}
