using Akuma.Core.Setup;

namespace Akuma.Core.Tests;

public sealed class DataMigrationTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "akuma-mig-" + Guid.NewGuid().ToString("N"));
    string Old => Path.Combine(_root, "old");
    string New => Path.Combine(_root, "new");

    public DataMigrationTests()
    {
        Directory.CreateDirectory(Path.Combine(Old, "sessions"));
        Directory.CreateDirectory(New);
        File.WriteAllText(Path.Combine(Old, "journal.json"), "old journal");
        File.WriteAllText(Path.Combine(Old, "sessions", "a.json"), "old a");
        File.WriteAllText(Path.Combine(Old, "sessions", "b.json"), "old b");
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    [Fact]
    public void A_locked_file_is_reported_and_copied_on_the_next_start_without_overwriting_new_data()
    {
        Directory.CreateDirectory(Path.Combine(New, "sessions"));
        File.WriteAllText(Path.Combine(New, "sessions", "b.json"), "new b"); // recorded by the new version meanwhile

        using (new FileStream(Path.Combine(Old, "journal.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var skipped = DataMigration.Run(Old, New);
            Assert.Equal(["journal.json"], skipped);
            Assert.False(File.Exists(Path.Combine(New, DataMigration.Mark))); // not done yet: tried again later
        }

        Assert.Empty(DataMigration.Run(Old, New));
        Assert.Equal("old journal", File.ReadAllText(Path.Combine(New, "journal.json")));
        Assert.Equal("old a", File.ReadAllText(Path.Combine(New, "sessions", "a.json")));
        Assert.Equal("new b", File.ReadAllText(Path.Combine(New, "sessions", "b.json")));
        Assert.True(File.Exists(Path.Combine(New, DataMigration.Mark)));
    }

    static readonly string Ls = Path.Combine("WebView2", "EBWebView", "Default", "Local Storage", "leveldb");

    void OldSettings(string text)
    {
        Directory.CreateDirectory(Path.Combine(Old, Ls));
        File.WriteAllText(Path.Combine(Old, Ls, "000003.log"), text);
    }

    [Fact]
    public void Locked_settings_are_retried_even_after_WebView2_made_an_empty_profile()
    {
        OldSettings("theme=dark");
        using (new FileStream(Path.Combine(Old, Ls, "000003.log"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Contains("настройки интерфейса", DataMigration.Run(Old, New));
            Assert.False(File.Exists(Path.Combine(New, DataMigration.SettingsMark)));
        }
        Directory.CreateDirectory(Path.Combine(New, Ls)); // WebView2 started meanwhile with default settings
        File.WriteAllText(Path.Combine(New, Ls, "000003.log"), "defaults");

        Assert.Empty(DataMigration.Run(Old, New));
        Assert.Equal("theme=dark", File.ReadAllText(Path.Combine(New, Ls, "000003.log")));
        Assert.True(File.Exists(Path.Combine(New, DataMigration.SettingsMark)));
    }

    [Fact]
    public void Settings_are_moved_for_users_whose_0_9_5_already_marked_the_move_done()
    {
        OldSettings("theme=dark");
        File.WriteAllText(Path.Combine(New, DataMigration.Mark), ""); // left by 0.9.5, which never moved the settings
        Assert.Empty(DataMigration.Run(Old, New));
        Assert.Equal("theme=dark", File.ReadAllText(Path.Combine(New, Ls, "000003.log")));
    }

    [Fact]
    public void Settings_the_new_profile_already_has_are_kept()
    {
        OldSettings("theme=dark");
        Directory.CreateDirectory(Path.Combine(New, Ls));
        File.WriteAllText(Path.Combine(New, Ls, "000003.log"), "chosen in 0.9.6");
        Assert.Empty(DataMigration.Run(Old, New));
        Assert.Equal("chosen in 0.9.6", File.ReadAllText(Path.Combine(New, Ls, "000003.log")));
    }
}
