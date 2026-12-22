using System.Xml.Linq;
using Akuma.Core.Setup;

namespace Akuma.Core.Tests;

public class AutostartTests
{
    static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    static string Value(XDocument d, string name) => d.Descendants(Ns + name).First().Value;

    [Fact]
    public void Task_starts_hidden_elevated_and_never_times_out()
    {
        var d = XDocument.Parse(Autostart.TaskXml(@"C:\Program Files\A & B\Akuma.exe", "S-1-5-21-1"));
        Assert.Equal(@"C:\Program Files\A & B\Akuma.exe", Value(d, "Command"));
        Assert.Equal(@"C:\Program Files\A & B", Value(d, "WorkingDirectory"));
        Assert.Equal("--tray", Value(d, "Arguments"));
        Assert.Equal("HighestAvailable", Value(d, "RunLevel"));
        Assert.Equal("PT0S", Value(d, "ExecutionTimeLimit"));
        Assert.All(d.Descendants(Ns + "UserId"), u => Assert.Equal("S-1-5-21-1", u.Value));
    }

    [Fact]
    public void Missing_task_is_off_and_removing_it_is_fine()
    {
        string user = "test-" + Guid.NewGuid().ToString("N");
        Assert.False(Autostart.IsOn(user, @"C:\nowhere\Akuma.exe"));
        Autostart.Disable(user);
    }

    [Theory]
    [InlineData("""[{"tag_name":"v0.9.6"},{"tag_name":"v0.9.7","prerelease":true},{"tag_name":"v0.9.5"}]""", "0.9.7")]
    [InlineData("""[{"tag_name":"1.0"}]""", "1.0.0")]
    [InlineData("""[{"tag_name":"nightly"}]""", null)]
    [InlineData("""{"message":"Not Found"}""", null)]
    public void Reads_the_release_tag(string json, string? expected) => Assert.Equal(expected, UpdateCheck.Parse(json)?.ToString());

    [Theory]
    [InlineData("0.9.7", "0.9.6.0", true)]
    [InlineData("0.9.6", "0.9.6.0", false)]
    [InlineData("0.9.5", "0.9.6.0", false)]
    [InlineData("0.10.0", "0.9.6.0", true)]
    public void Newer_only_when_the_number_is_higher(string latest, string current, bool newer) =>
        Assert.Equal(newer, UpdateCheck.IsNewer(Version.Parse(latest), Version.Parse(current)));
}
