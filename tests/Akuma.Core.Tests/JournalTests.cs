using Akuma.Core.Tweaks;

namespace Akuma.Core.Tests;

public sealed class JournalTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "akuma-journal-" + Guid.NewGuid().ToString("N"));
    string File_ => Path.Combine(_dir, "journal.json");

    public JournalTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    static JournalEntry Entry(string id) => new(id, new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.FromHours(1)),
        new Dictionary<string, ActionState> { [@"reg:HKCU\X\V"] = new(true, "1"), ["svc:Fax"] = new(true, "Manual", false) });

    [Fact]
    public void Put_survives_reopen()
    {
        new Journal(File_).Put(Entry("ad-id-off"));
        var e = new Journal(File_).Get("ad-id-off");
        Assert.NotNull(e);
        Assert.Equal("1", e!.Before[@"reg:HKCU\X\V"].Value);
        Assert.False(e.Before["svc:Fax"].Running);
    }

    [Fact]
    public void Remove_survives_reopen()
    {
        var j = new Journal(File_);
        j.Put(Entry("ad-id-off"));
        j.Remove("ad-id-off");
        Assert.Null(new Journal(File_).Get("ad-id-off"));
    }

    [Fact]
    public void Missing_file_is_empty()
    {
        var j = new Journal(File_);
        Assert.Null(j.Get("x"));
        Assert.Null(j.BrokenFile);
    }

    [Fact]
    public void Broken_file_is_set_aside()
    {
        File.WriteAllText(File_, "{oops");
        var j = new Journal(File_);
        Assert.Null(j.Get("x"));
        Assert.NotNull(j.BrokenFile);
        Assert.True(File.Exists(j.BrokenFile));
        Assert.False(File.Exists(File_));
    }

    [Fact]
    public void Leftover_tmp_does_not_break_reading()
    {
        new Journal(File_).Put(Entry("a"));
        File.WriteAllText(File_ + ".tmp", "garbage");
        Assert.NotNull(new Journal(File_).Get("a"));
    }

    [Fact]
    public void Locked_file_is_not_overwritten_and_changes_are_refused()
    {
        new Journal(File_).Put(Entry("ad-id-off"));
        string before = File.ReadAllText(File_);
        Journal j;
        using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.None)) j = new Journal(File_);
        Assert.Throws<InvalidOperationException>(() => j.Put(Entry("tailored-off")));
        Assert.Throws<InvalidOperationException>(() => j.Remove("ad-id-off"));
        Assert.Equal(before, File.ReadAllText(File_));
    }

    [Fact]
    public void Entry_with_an_empty_state_is_dropped()
    {
        File.WriteAllText(File_, """[{"tweakId":"ad-id-off","at":"2026-12-09T12:00:00+01:00","before":{"k":null}}]""");
        Assert.Null(new Journal(File_).Get("ad-id-off"));
    }

    [Theory]
    [InlineData(0)]    // what a power cut can leave: an empty file
    [InlineData(4096)] // or one full of zeros
    public void A_torn_file_does_not_cost_the_older_entries(int zeros)
    {
        var j = new Journal(File_);
        j.Put(Entry("ad-id-off"));
        j.Put(Entry("tailored-off"));
        File.WriteAllBytes(File_, new byte[zeros]);

        var again = new Journal(File_);
        Assert.NotNull(again.Get("ad-id-off"));
        Assert.Null(again.BrokenFile); // recovered: nothing to frighten the user with
        again.Put(Entry("activity-off"));
        Assert.NotNull(new Journal(File_).Get("ad-id-off"));
    }
}
