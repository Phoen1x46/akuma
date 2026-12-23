using Akuma.Core.Games;

namespace Akuma.Core.Tests;

[CollectionDefinition("Guard isolation", DisableParallelization = true)]
public class GuardIsolation { }

[Collection("Guard isolation")]
public class GuardRulesTests
{
    [Fact]
    public void EditableRulesPersistAndSystemServicesStayProtected()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        var before = ProtectedNames.Current;
        try
        {
            Assert.True(ProtectedNames.IsProtected("happ.exe"));
            ProtectedNames.Save(path, ["Music Player.exe", "music player", "*audio*"]);
            Assert.Equal(2, ProtectedNames.Current.Length);
            Assert.False(ProtectedNames.IsProtected("Happ"));
            Assert.False(GameDetector.IsExcluded("audioGame.exe"));
            Assert.True(ProtectedNames.IsProtected("audioMixer"));
            Assert.True(ProtectedNames.IsProtectedPath(@"C:\Program Files\Music Player\helper.exe"));
            // a name with a space in a command without quotes
            Assert.True(ProtectedNames.IsProtectedCommand(@"C:\Apps\Music Player.exe --min"));
            Assert.False(ProtectedNames.IsProtectedCommand(@"C:\Apps\Music Editor.exe --min"));
            Assert.True(ProtectedNames.IsProtectedService("BITS"));
            Assert.True(ProtectedNames.IsProtectedService("wuauserv"));
            Assert.Throws<InvalidOperationException>(() => ProtectedNames.Save(path, ["*"]));
            Assert.True(ProtectedNames.IsProtected("music player.exe"));
            File.WriteAllText(path, """["editor.exe"]""");
            ProtectedNames.Load(path);
            Assert.True(ProtectedNames.IsProtected("Editor"));
            Assert.False(ProtectedNames.IsProtected("Music Player"));
            // a damaged file must not silently drop the protection
            File.WriteAllText(path, "{ not json");
            Assert.Throws<InvalidOperationException>(() => ProtectedNames.Load(path));
            Assert.True(ProtectedNames.IsProtected("happ.exe"));
            Assert.True(ProtectedNames.IsProtected("AmneziaVPN.exe"));
            // an empty list the user saved is their choice (public build: nothing is locked)
            File.WriteAllText(path, "[]");
            ProtectedNames.Load(path);
            Assert.Empty(ProtectedNames.Locked);
            Assert.False(ProtectedNames.IsProtected("happ.exe"));
            // no file: the suggested rules
            File.Delete(path);
            ProtectedNames.Load(path);
            Assert.True(ProtectedNames.IsProtected("winws.exe"));
        }
        finally
        {
            ProtectedNames.Save(path, before);
            File.Delete(path);
        }
    }
}
