using Akuma.Core.Setup;

namespace Akuma.Core.Tests;

/// <summary>Alone: for a moment the variables of the whole test process are missing.</summary>
[CollectionDefinition(nameof(WindowsFoldersTests), DisableParallelization = true)]
[Collection(nameof(WindowsFoldersTests))]
public class WindowsFoldersTests
{
    [Fact]
    public void Variables_get_the_folders_windows_itself_names()
    {
        // on a healthy PC the real folders are what the variables already say, so nothing changes for the tests running beside this one
        string[] names = ["SystemDrive", "ALLUSERSPROFILE", "ProgramData", "PUBLIC", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "ProgramFiles",
            "ProgramFiles(x86)", "ProgramW6432", "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432"];
        var before = names.ToDictionary(n => n, Environment.GetEnvironmentVariable);
        WindowsFolders.SetVariables();
        Assert.All(names, n => Assert.Equal(before[n], Environment.GetEnvironmentVariable(n), ignoreCase: true));
        Assert.Equal(Environment.GetEnvironmentVariable("USERPROFILE"), Environment.GetEnvironmentVariable("HOMEDRIVE") + Environment.GetEnvironmentVariable("HOMEPATH"));
    }
}
