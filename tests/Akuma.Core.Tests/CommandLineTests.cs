using Akuma.Core.Background;

namespace Akuma.Core.Tests;

public class CommandLineTests
{
    [Fact]
    public void Quoted_path_with_arguments() =>
        Assert.Equal(@"C:\Program Files\Steam\steam.exe", CommandLine.ExePath(@"""C:\Program Files\Steam\steam.exe"" -silent"));

    [Fact]
    public void Unquoted_path_with_arguments() =>
        Assert.Equal(@"C:\Tools\a.exe", CommandLine.ExePath(@"C:\Tools\a.exe /min"));

    [Fact]
    public void Environment_variables_are_expanded() =>
        Assert.Equal(Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\X\x.exe"), CommandLine.ExePath(@"%ProgramFiles%\X\x.exe"));

    [Fact]
    public void No_exe_gives_null() => Assert.Null(CommandLine.ExePath("just text"));
}
