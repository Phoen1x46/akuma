using Akuma.Core.Games;

namespace Akuma.Core.Tests;

public class GameDetectorTests
{
    static readonly DateTimeOffset T0 = new(2026, 12, 8, 20, 0, 0, TimeSpan.Zero);

    static WindowFacts W(int pid = 100, string exe = "game.exe", string? path = @"C:\Games\Game\game.exe",
        bool covers = true, double gpu = 50) => new(pid, exe, path, "Game", covers, gpu);

    static int? Feed(GameDetector d, params (double At, WindowFacts? W)[] steps)
    {
        int? last = null;
        foreach (var (at, w) in steps) last = d.Update(w, T0.AddSeconds(at));
        return last;
    }

    [Fact]
    public void Fullscreen_with_gpu_for_5s_is_game()
    {
        var d = new GameDetector();
        Assert.Null(Feed(d, (0, W()), (2, W()), (4, W())));
        Assert.Equal(100, d.Update(W(), T0.AddSeconds(5)));
        Assert.Equal(100, d.Update(W(), T0.AddSeconds(7)));
    }

    [Fact]
    public void Needs_5_seconds_continuous()
    {
        var d = new GameDetector();
        Assert.Null(Feed(d, (0, W()), (2, W()), (4, W(pid: 200, exe: "other.exe")), (6, W()), (8, W()), (10, W())));
        Assert.Equal(100, d.Update(W(), T0.AddSeconds(11)));
    }

    [Fact]
    public void Losing_focus_resets()
    {
        var d = new GameDetector();
        Assert.Null(Feed(d, (0, W()), (3, null), (4, W()), (8, W())));
    }

    [Fact]
    public void Library_path_without_fullscreen_is_game()
    {
        var d = new GameDetector();
        var w = W(exe: "dota2.exe", path: @"D:\SteamLibrary\steamapps\common\dota 2 beta\game\bin\win64\dota2.exe", covers: false, gpu: 40);
        Assert.Equal(100, Feed(d, (0, w), (2, w), (5, w)));
    }

    [Fact]
    public void Windowed_app_outside_libraries_is_not_game()
    {
        var d = new GameDetector();
        var w = W(exe: "blender.exe", path: @"C:\Program Files\Blender\blender.exe", covers: false, gpu: 90);
        Assert.Null(Feed(d, (0, w), (5, w), (10, w)));
    }

    [Fact]
    public void Browser_fullscreen_video_is_not_game()
    {
        var d = new GameDetector();
        var w = W(exe: "chrome.exe", path: @"C:\Program Files\Google\Chrome\Application\chrome.exe", gpu: 30);
        Assert.Null(Feed(d, (0, w), (5, w), (10, w)));
    }

    [Theory]
    [InlineData("Akuma.exe")]
    [InlineData("AmneziaVPN.exe")]
    [InlineData("msedgewebview2.exe")]
    [InlineData("explorer.exe")]
    public void Excluded_never_games(string exe)
    {
        var d = new GameDetector();
        var w = W(exe: exe, path: @"D:\SteamLibrary\steamapps\common\x\" + exe);
        Assert.Null(Feed(d, (0, w), (5, w), (10, w)));
    }

    [Fact]
    public void Low_gpu_fullscreen_is_not_game()
    {
        var d = new GameDetector();
        Assert.Null(Feed(d, (0, W(gpu: 5)), (5, W(gpu: 5)), (10, W(gpu: 5))));
    }

    [Theory]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe", true)]
    [InlineData(@"C:\Program Files\Epic Games\Fortnite\FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe", true)]
    [InlineData(@"C:\XboxGames\Sea of Thieves\Content\SoTGame.exe", true)]
    [InlineData(@"C:\Riot Games\VALORANT\live\VALORANT.exe", true)]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe", false)]
    [InlineData(null, false)]
    public void Game_libraries(string? path, bool expected) => Assert.Equal(expected, GameDetector.InGameLibrary(path));

    [Fact]
    public void Library_folder_is_game_name()
    {
        Assert.Equal("dota 2 beta", GameDetector.LibraryFolder(@"D:\SteamLibrary\steamapps\common\dota 2 beta\game\bin\win64\dota2.exe"));
        Assert.Equal("Fortnite", GameDetector.LibraryFolder(@"C:\Program Files\Epic Games\Fortnite\FortniteGame\Binaries\Win64\x.exe"));
        Assert.Null(GameDetector.LibraryFolder(@"C:\Tools\x.exe"));
    }

    [Theory]
    [InlineData("EpicGamesLauncher.exe", @"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe")]
    [InlineData("Battle.net.exe", @"C:\Program Files (x86)\Battle.net\Battle.net.exe")]
    [InlineData("RiotClientUx.exe", @"C:\Riot Games\Riot Client\UX\RiotClientUx.exe")]
    [InlineData("LeagueClientUx.exe", @"C:\Riot Games\League of Legends\LeagueClientUx.exe")]
    public void Launchers_in_library_folders_are_not_games(string exe, string path)
    {
        var d = new GameDetector();
        Assert.Null(Feed(d, (0, W(exe: exe, path: path, covers: false)), (6, W(exe: exe, path: path, covers: false))));
    }
}
