using Akuma.Core.Nvidia;

namespace Akuma.Core.Tests;

/// <summary>NVIDIA's settings database in memory: the global profile, games, NVIDIA's own (predefined) values and driver defaults.</summary>
sealed class FakeDrs : IDrs
{
    public const string Global = "Base Profile";
    public readonly Dictionary<string, Dictionary<uint, (uint Value, bool Predefined, DrsType Type)>> Profiles = new()
    {
        [Global] = [],
        ["Counter-strike 2"] = new() { [0x1057EB71] = (1, true, DrsType.Dword), [0x100D51F7] = (0, true, DrsType.WString) },
    };
    public readonly Dictionary<string, string> Exes = new(StringComparer.OrdinalIgnoreCase) { ["cs2.exe"] = "Counter-strike 2" };
    public readonly Dictionary<uint, uint> Defaults = new()
    {
        [0x1057EB71] = 5, [0x10835002] = 0, [0x00A879CF] = 0x60925292, [0x10D2BB16] = 0, [0x101E61A9] = 1, [0x00AC8497] = 0x4000,
    };
    public int Saves, SetCalls;
    public int? FailOnSet;
    public readonly List<string> Files = [];
    public string? Loaded;

    public void Reload() { }
    public string GlobalProfile() => Global;
    IReadOnlyList<DrsProfileInfo> IDrs.Profiles() => Profiles.Select(p => new DrsProfileInfo(p.Key, p.Key != "Mine", 1, p.Value.Count)).ToList();
    public DrsProfileInfo? Find(string profile) => Profiles.TryGetValue(profile, out var s) ? new(profile, true, 1, s.Count) : null;
    public string? FindByExe(string exe) => Exes.GetValueOrDefault(exe);
    public IReadOnlyList<string> Apps(string profile) => Exes.Where(e => e.Value == profile).Select(e => e.Key).ToList();
    public IReadOnlyList<DrsSetting> Settings(string profile) =>
        Of(profile).Select(s => Setting(s.Key, s.Value, DrsLocation.Current)).ToList();

    Dictionary<uint, (uint Value, bool Predefined, DrsType Type)> Of(string profile) =>
        Profiles.TryGetValue(profile, out var s) ? s : throw new NvApiException(-163, "Find");

    static DrsSetting Setting(uint id, (uint Value, bool Predefined, DrsType Type) v, DrsLocation where) =>
        new(id, $"Setting {id:X8}", v.Type, where, v.Predefined, v.Type == DrsType.Dword ? v.Value : null,
            v.Predefined && v.Type == DrsType.Dword ? v.Value : null, v.Type == DrsType.Dword ? null : "Buffers=(Depth)");

    public DrsSetting? Get(string profile, uint id) =>
        Of(profile).TryGetValue(id, out var own) ? Setting(id, own, DrsLocation.Current)
        : Profiles[Global].TryGetValue(id, out var g) ? Setting(id, g, DrsLocation.Global) : null;

    public uint? DefaultValue(uint id) => Defaults.TryGetValue(id, out var v) ? v : null;

    public void Set(string profile, uint id, uint value)
    {
        if (++SetCalls == FailOnSet) throw new NvApiException(-137, "SetSetting");
        Of(profile)[id] = (value, false, DrsType.Dword);
    }

    public void Delete(string profile, uint id) => Of(profile).Remove(id);
    public readonly Dictionary<(string, uint), uint> Predefined = new() { [("Counter-strike 2", 0x1057EB71)] = 1 };
    public void RestoreDefault(string profile, uint id)
    {
        if (Predefined.TryGetValue((profile, id), out var v)) Of(profile)[id] = (v, true, DrsType.Dword);
        else Of(profile).Remove(id);
    }
    public void CreateProfile(string name, string exe)
    {
        if (Profiles.ContainsKey(name)) throw new NvApiException(-164, "CreateProfile");
        Profiles[name] = [];
        Exes[exe] = name;
    }
    public void DeleteProfile(string name) => Profiles.Remove(name);
    public void Save() => Saves++;
    public void SaveToFile(string path) { Files.Add(path); File.WriteAllText(path, "backup"); }
    public void LoadFromFile(string path) => Loaded = path;
    public IReadOnlyList<(uint Id, string Name)> Available() => [(0x10835002, "Frame Rate Limiter"), (0x1057EB71, "Power management mode")];
    public void Dispose() { }
}

public sealed class NvidiaProfilesTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "akuma-nvp-" + Guid.NewGuid().ToString("N"));
    readonly FakeDrs _drs = new();
    readonly NvidiaProfiles _p;
    const string Cs2 = "Counter-strike 2";

    public NvidiaProfilesTests()
    {
        Directory.CreateDirectory(_dir);
        _p = New();
    }

    NvidiaProfiles New() => new(_drs, Path.Combine(_dir, "nvidia-journal.json"), Path.Combine(_dir, "backups"), () => new DateTime(2026, 12, 9, 18, 30, 5));

    public void Dispose() => Directory.Delete(_dir, true);

    NvItemView Item(string profile, string key) => _p.Friendly(profile).Single(i => i.Key == key);

    [Fact]
    public void Friendly_shows_current_choice_and_source()
    {
        var power = Item(Cs2, "power");
        Assert.Equal("Максимальная производительность", power.Choices[power.Current]);
        Assert.Equal("nvidia", power.Source); // NVIDIA's own value for this game
        var g = Item(FakeDrs.Global, "power");
        Assert.Equal("Оптимальное энергопотребление", g.Choices[g.Current]);
        Assert.Equal("default", g.Source);
        Assert.False(g.CanRevert);
    }

    [Fact]
    public void Unknown_value_is_own()
    {
        _drs.Profiles[FakeDrs.Global][0x10835002] = (77, false, DrsType.Dword);
        var frl = Item(FakeDrs.Global, "frl");
        Assert.Equal(-1, frl.Current);
        Assert.Equal("Своё значение (0x0000004D)", frl.CurrentText);
    }

    [Fact]
    public void Inherited_from_global()
    {
        _drs.Profiles[FakeDrs.Global][0x10835002] = (141, false, DrsType.Dword);
        var frl = Item(Cs2, "frl");
        Assert.Equal("141", frl.Choices[frl.Current]);
        Assert.Equal("global", frl.Source);
    }

    [Fact]
    public void Choose_writes_backup_journal_and_saves()
    {
        var first = _p.Choose(FakeDrs.Global, "frl", 3);
        Assert.Equal(Path.Combine(_dir, "backups", "nvidia-20261209-183005.txt"), first);
        Assert.Null(_p.Choose(FakeDrs.Global, "power", 2)); // one backup per session
        Assert.Single(_drs.Files);
        Assert.Equal(first, _p.LastBackup);
        Assert.Equal(141u, _drs.Profiles[FakeDrs.Global][0x10835002].Value);
        Assert.Equal(2, _drs.Saves);
        var frl = Item(FakeDrs.Global, "frl");
        Assert.Equal("profile", frl.Source);
        Assert.True(frl.CanRevert);
        Assert.True(File.Exists(Path.Combine(_dir, "nvidia-journal.json")));
    }

    [Fact]
    public void First_prior_value_wins_and_survives_a_restart()
    {
        _p.Choose(Cs2, "power", 0);
        _p.Choose(Cs2, "power", 2);
        var again = New();
        again.Revert(Cs2, again.IdsOf("power"));
        Assert.Equal((1u, true, DrsType.Dword), _drs.Profiles[Cs2][0x1057EB71]); // NVIDIA's own value is back, as NVIDIA's
        Assert.False(again.Friendly(Cs2).Single(i => i.Key == "power").CanRevert);
    }

    [Fact]
    public void Revert_of_a_setting_that_was_not_there_deletes_it()
    {
        _p.Choose(Cs2, "frl", 2);
        _p.Revert(Cs2, _p.IdsOf("frl"));
        Assert.False(_drs.Profiles[Cs2].ContainsKey(0x10835002));
    }

    [Fact]
    public void Default_restores_and_forgets_journal()
    {
        _p.Choose(Cs2, "power", 0);
        _p.Default(Cs2, _p.IdsOf("power"));
        Assert.Equal((1u, true, DrsType.Dword), _drs.Profiles[Cs2][0x1057EB71]);
        Assert.False(Item(Cs2, "power").CanRevert);
    }

    [Fact]
    public void Partial_failure_puts_back()
    {
        _drs.FailOnSet = 2; // anisotropy writes the mode, then fails on the level
        var ex = Assert.Throws<NvApiException>(() => _p.Choose(Cs2, "aniso", 4));
        Assert.Equal("Нужны права администратора", ex.Message);
        Assert.False(_drs.Profiles[Cs2].ContainsKey(0x10D2BB16));
        Assert.False(_drs.Profiles[Cs2].ContainsKey(0x101E61A9));
        Assert.False(Item(Cs2, "aniso").CanRevert);
    }

    [Fact]
    public void Full_lists_settings_with_hex_and_readonly_types()
    {
        var rows = _p.Full(Cs2);
        var power = rows.Single(r => r.Id == 0x1057EB71);
        Assert.Equal("0x1057EB71", power.IdText);
        Assert.Equal("Режим управления питанием", power.Title);
        Assert.Equal("0x00000001 (1)", power.Value);
        Assert.Equal("nvidia", power.Source);
        Assert.True(power.Editable);
        var text = rows.Single(r => r.Id == 0x100D51F7);
        Assert.False(text.Editable);
        Assert.Equal("Buffers=(Depth)", text.Value);
    }

    [Fact]
    public void SetRaw_only_dword()
    {
        _p.SetRaw(Cs2, 0x10835002, 90);
        Assert.Equal(90u, _drs.Profiles[Cs2][0x10835002].Value);
        var ex = Assert.Throws<InvalidOperationException>(() => _p.SetRaw(Cs2, 0x100D51F7, 1));
        Assert.Equal("Эту настройку можно только смотреть", ex.Message);
        Assert.Throws<InvalidOperationException>(() => _p.SetRaw(Cs2, 0x12345678, 1)); // the driver knows no such DWORD
    }

    [Fact]
    public void Game_without_profile_creates_one()
    {
        Assert.Equal(Cs2, _p.CreateGameProfile("CS2", "cs2.exe")); // already has one: nothing is made
        Assert.Empty(_drs.Files);
        var made = _p.CreateGameProfile("Mine", "mine.exe");
        Assert.Equal("Mine", made);
        Assert.Equal("Mine", _drs.FindByExe("mine.exe"));
        Assert.Single(_drs.Files); // backed up first
        Assert.Equal("Counter-strike 2 (Akuma)", _p.CreateGameProfile(Cs2, "other.exe")); // the name is taken
    }

    [Fact]
    public void Vrr_mode_only_in_global()
    {
        Assert.Contains(_p.Friendly(FakeDrs.Global), i => i.Key == "vrrmode");
        Assert.DoesNotContain(_p.Friendly(Cs2), i => i.Key == "vrrmode");
    }

    [Fact]
    public void Restore_backup_loads_saves_and_forgets_this_session()
    {
        Assert.Throws<InvalidOperationException>(_p.RestoreBackup); // nothing to restore yet
        _p.Choose(Cs2, "frl", 1);
        var target = _p.LastBackup;
        int saves = _drs.Saves;
        _p.RestoreBackup();
        Assert.Equal(target, _drs.Loaded);
        Assert.Equal(saves + 1, _drs.Saves);
        Assert.Equal(2, _drs.Files.Count); // the state before the restore was saved first
        Assert.NotEqual(target, _p.LastBackup); // so the next «Вернуть как было» undoes the restore
        Assert.False(Item(Cs2, "frl").CanRevert);
    }

    [Fact]
    public void Default_keeps_the_users_own_value_for_revert()
    {
        _drs.Profiles[Cs2][0x10835002] = (77, false, DrsType.Dword); // set earlier in the NVIDIA app
        _p.Default(Cs2, _p.IdsOf("frl"));
        Assert.False(_drs.Profiles[Cs2].ContainsKey(0x10835002));
        Assert.True(Item(Cs2, "frl").CanRevert);
        _p.Revert(Cs2, _p.IdsOf("frl"));
        Assert.Equal(77u, _drs.Profiles[Cs2][0x10835002].Value);
    }

    [Fact]
    public void Revert_does_not_overwrite_a_newer_change_made_elsewhere()
    {
        _p.Choose(Cs2, "frl", 3); // 141
        _drs.Profiles[Cs2][0x10835002] = (60, false, DrsType.Dword); // then 60 in the NVIDIA app
        Assert.False(Item(Cs2, "frl").CanRevert);
        _p.Revert(Cs2, _p.IdsOf("frl"));
        Assert.Equal(60u, _drs.Profiles[Cs2][0x10835002].Value);
    }

    [Fact]
    public void Broken_journal_is_kept_aside_and_reported()
    {
        File.WriteAllText(Path.Combine(_dir, "nvidia-journal.json"), "{ broken");
        var p = New();
        Assert.True(p.JournalBroken);
        Assert.True(File.Exists(Path.Combine(_dir, "nvidia-journal.json.broken")));
        p.Choose(Cs2, "frl", 1);
        Assert.Equal("{ broken", File.ReadAllText(Path.Combine(_dir, "nvidia-journal.json.broken")));
    }

    [Fact]
    public void Aniso_game_decides_whatever_the_level()
    {
        _drs.Profiles[Cs2][0x10D2BB16] = (0, false, DrsType.Dword);
        _drs.Profiles[Cs2][0x101E61A9] = (8, false, DrsType.Dword);
        Assert.Equal("Решает игра", Item(Cs2, "aniso").CurrentText);
    }

    [Fact]
    public void Catalog_ids_unique_and_choices_distinct()
    {
        Assert.Equal(20, NvidiaCatalog.Items.Count);
        Assert.Equal(NvidiaCatalog.Items.Count, NvidiaCatalog.Items.Select(i => i.Key).Distinct().Count());
        Assert.Equal(NvidiaCatalog.Items.Sum(i => i.Ids.Length), NvidiaCatalog.Items.SelectMany(i => i.Ids).Distinct().Count());
        foreach (var i in NvidiaCatalog.Items)
        {
            Assert.Equal(i.Choices.Length, i.Choices.Select(c => string.Join(",", c.Writes)).Distinct().Count());
            Assert.All(i.Choices, c => Assert.Equal(i.Ids.Order(), c.Writes.Select(w => w.Id).Order()));
        }
    }
}
