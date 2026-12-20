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

    [Fact]
    public void Interface_settings_are_carried_over_but_never_replace_new_ones()
    {
        var ls = Path.Combine("WebView2", "EBWebView", "Default", "Local Storage", "leveldb");
        Directory.CreateDirectory(Path.Combine(Old, ls));
        File.WriteAllText(Path.Combine(Old, ls, "000003.log"), "theme");
        Assert.Empty(DataMigration.Run(Old, New));
        Assert.Equal("theme", File.ReadAllText(Path.Combine(New, ls, "000003.log")));
    }
}
