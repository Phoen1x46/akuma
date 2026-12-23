using Akuma.Core.Nvidia;

namespace Akuma.Core.Tests;

/// <summary>«Вернуть как было» and «Откатить» together, against a fake driver whose backup files really hold the settings.</summary>
public sealed class NvidiaRestoreTests : IDisposable
{
    const uint Frl = 0x10835002, Power = 0x1057EB71;
    const string Cs2 = "Counter-strike 2";

    sealed class SnapDrs : IDrs
    {
        public readonly FakeDrs D = new();
        readonly Dictionary<string, Dictionary<string, Dictionary<uint, (uint, bool, DrsType)>>> _files = [];
        public void Reload() { }
        public string GlobalProfile() => D.GlobalProfile();
        public IReadOnlyList<DrsProfileInfo> Profiles() => ((IDrs)D).Profiles();
        public DrsProfileInfo? Find(string p) => D.Find(p);
        public string? FindByExe(string e) => D.FindByExe(e);
        public IReadOnlyList<string> Apps(string p) => D.Apps(p);
        public IReadOnlyList<DrsSetting> Settings(string p) => D.Settings(p);
        public DrsSetting? Get(string p, uint id) => D.Get(p, id);
        public uint? DefaultValue(uint id) => D.DefaultValue(id);
        public void Set(string p, uint id, uint v) => D.Set(p, id, v);
        public void Delete(string p, uint id) => D.Delete(p, id);
        public void RestoreDefault(string p, uint id) => D.RestoreDefault(p, id);
        public void CreateProfile(string n, string e) => D.CreateProfile(n, e);
        public void DeleteProfile(string n) => D.DeleteProfile(n);
        public void Save() => D.Save();
        public void SaveToFile(string path)
        {
            D.SaveToFile(path);
            _files[path] = D.Profiles.ToDictionary(p => p.Key, p => p.Value.ToDictionary(s => s.Key, s => s.Value));
        }
        public void LoadFromFile(string path)
        {
            D.LoadFromFile(path);
            D.Profiles.Clear();
            foreach (var (n, s) in _files[path]) D.Profiles[n] = s.ToDictionary(x => x.Key, x => x.Value);
        }
        public IReadOnlyList<(uint Id, string Name)> Available() => D.Available();
        public void Dispose() { }
    }

    readonly string _dir = Path.Combine(Path.GetTempPath(), "akuma-rev-" + Guid.NewGuid().ToString("N"));
    readonly SnapDrs _drs = new();
    DateTime _now = new(2026, 12, 9, 18, 0, 0);
    NvidiaProfiles New() => new(_drs, Path.Combine(_dir, "nvidia-journal.json"), Path.Combine(_dir, "backups"), () => _now = _now.AddMinutes(1));
    uint? Value(uint id) => _drs.D.Profiles[Cs2].TryGetValue(id, out var v) ? v.Value : null;
    public NvidiaRestoreTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Restore_undoes_only_the_change_made_since_the_last_restore()
    {
        var p = New();
        p.Choose(Cs2, "frl", 3);      // 141: the user does not like it
        p.RestoreBackup();            // «Вернуть как было»
        Assert.Null(Value(Frl));      // good: gone
        p.Choose(Cs2, "power", 0);    // another change, same run
        p.RestoreBackup();            // «Вернуть как было» again
        Assert.Equal(1u, Value(Power));
        Assert.Null(Value(Frl));      // the state before the change had no frame limit
    }

    [Fact]
    public void Revert_after_default_does_not_overwrite_a_newer_change_made_elsewhere()
    {
        _drs.D.Profiles[Cs2][Frl] = (77, false, DrsType.Dword);
        var p = New();
        p.Default(Cs2, [Frl]);                                  // «По умолчанию»
        _drs.D.Profiles[Cs2][Frl] = (60, false, DrsType.Dword); // then 60 in the NVIDIA app
        p.Revert(Cs2, [Frl]);
        Assert.Equal(60u, Value(Frl));
    }

    [Fact]
    public void Undoing_a_restore_keeps_the_per_setting_revert()
    {
        var p = New();
        p.Choose(Cs2, "frl", 3);
        p.RestoreBackup();
        p.RestoreBackup();            // undo of the restore: 141 is back
        Assert.Equal(141u, Value(Frl));
        Assert.True(p.Friendly(Cs2).Single(i => i.Key == "frl").CanRevert);
    }

    [Fact]
    public void Restore_keeps_the_revert_of_a_change_from_an_earlier_run()
    {
        New().Choose(Cs2, "frl", 3);  // run 1: 141
        var p = New();                // run 2
        p.Choose(Cs2, "frl", 1);      // 60
        p.RestoreBackup();            // back to 141, still Akuma's value
        Assert.Equal(141u, Value(Frl));
        Assert.True(p.Friendly(Cs2).Single(i => i.Key == "frl").CanRevert);
    }

    [Fact]
    public void A_damaged_journal_is_replaced_by_the_previous_one()
    {
        var p = New();
        p.Choose(Cs2, "frl", 3);
        p.Choose(Cs2, "power", 0);
        File.WriteAllBytes(Path.Combine(_dir, "nvidia-journal.json"), new byte[64]);
        var again = New();
        Assert.False(again.JournalBroken);
        Assert.True(again.Friendly(Cs2).Single(i => i.Key == "frl").CanRevert);
    }

    [Fact]
    public void Games_with_the_same_exe_name_are_told_apart_by_their_folder()
    {
        _drs.D.Exes["nfs.exe"] = "nfs";
        _drs.D.Exes["D:/SteamLibrary/steamapps/common/Need for Speed Undercover/nfs.exe"] = "Need for Speed: Undercover";
        var p = New();
        Assert.Equal("Need for Speed: Undercover", p.ProfileOf("nfs.exe", @"D:\SteamLibrary\steamapps\common\Need for Speed Undercover\nfs.exe"));
        Assert.Equal("nfs", p.ProfileOf("nfs.exe", null)); // a match recorded before the path was kept
        Assert.Equal("Need for Speed: Undercover", p.CreateGameProfile("NFS", "nfs.exe", @"D:\SteamLibrary\steamapps\common\Need for Speed Undercover\nfs.exe"));
    }
}
