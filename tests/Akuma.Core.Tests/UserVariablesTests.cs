using Akuma.Core.Background;

namespace Akuma.Core.Tests;

public class UserVariablesTests
{
    [Fact]
    public void The_users_own_variables_are_looked_up_where_windows_keeps_them()
    {
        string? Stored(string name) => name == "MY_TOOLS" ? @"D:\Tools" : null;
        Assert.Equal(@"D:\Tools\vpn.exe -x", UserVariables.Expand(@"%MY_TOOLS%\vpn.exe -x", Stored));
        Assert.Equal(Environment.GetEnvironmentVariable("TEMP") + @"\a.exe", UserVariables.Expand(@"%TEMP%\a.exe", Stored));
        Assert.Equal("%NOBODY_HAS_THIS% 100%", UserVariables.Expand("%NOBODY_HAS_THIS% 100%", Stored)); // unknown stays as it is
        Assert.Equal(@"x.exe 50% D:\Tools\start.cmd", UserVariables.Expand(@"x.exe 50% %MY_TOOLS%\start.cmd", Stored));
        Assert.Equal(@"D:\Zapret\bin\start.cmd", UserVariables.Expand(@"%OUTER%\start.cmd", n => n switch { "OUTER" => @"%BASE%\bin", "BASE" => @"D:\Zapret", _ => null }));
        Assert.Equal("%SELF%%SELF%%SELF%%SELF%", UserVariables.Expand("%SELF%", _ => "%SELF%%SELF%")); // ends
        Assert.Equal("plain", UserVariables.Expand("plain", _ => throw new InvalidOperationException("not asked")));
    }
}
