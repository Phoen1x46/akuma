namespace Akuma.Core.Games;

/// <summary>Окно переднего плана: процесс, путь к exe, закрывает ли окно весь монитор, загрузка 3D-движка видеокарты этим процессом.</summary>
public sealed record WindowFacts(int Pid, string Exe, string? Path, string Title, bool CoversMonitor, double GpuPct);

/// <summary>
/// Игра — процесс, который 5 с подряд держит окно на переднем плане и либо лежит в папке игровой библиотеки (Steam, Epic,
/// Xbox и т. п.) и грузит видеокарту ≥ 3 %, либо закрывает весь монитор и грузит её ≥ 15 %.
/// </summary>
public sealed class GameDetector
{
    public static readonly TimeSpan ConfirmAfter = TimeSpan.FromSeconds(5);
    const double MinGpuPct = 15;
    /// <summary>In a library folder almost everything is a game, and a light one (or Dota 2 on a strong card) needs little of the GPU.</summary>
    const double MinLibraryGpuPct = 3;

    static readonly string[] Libraries =
    [
        @"\steamapps\common\", @"\epic games\", @"\xboxgames\", @"\riot games\", @"\battle.net\",
        @"\gog galaxy\games\", @"\ubisoft game launcher\games\", @"\ea games\",
    ];

    static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        "akuma", "msedgewebview2", "explorer", "dwm", "chrome", "msedge", "firefox", "opera", "brave", "browser",
        "vivaldi", "zen", "librewolf", "waterfox", "floorp", "thorium", "arc", "iexplore",
        "obs64", "discord", "steamwebhelper", "applicationframehost",
        "vlc", "mpv", "mpvnet", "mpc-hc", "mpc-hc64", "mpc-be", "mpc-be64", "potplayer", "potplayer64", "potplayermini", "potplayermini64",
        "wmplayer", "microsoft.media.player", "video.ui", "kmplayer", "kmplayer64", "smplayer", "kodi", "plex", "stremio",
        // programs sold on Steam and in the Epic store
        "blender", "soundpad", "wallpaper32", "wallpaper64", "ui32", "krita", "aseprite", "unrealeditor", "ue4editor", "unity",
        "searchhost", "shellexperiencehost", "startmenuexperiencehost", "lockapp", "textinputhost",
        // launchers live in the same library folders and render with the GPU, but they are not games
        "epicgameslauncher", "battle.net", "riotclientservices", "riotclientux", "riotclientuxrender", "eadesktop", "eabackgroundservice",
        "ubisoftconnect", "upc", "galaxyclient", "steam", "gamelaunchhelper",
        "riot client", "leagueclient", "leagueclientux", "leagueclientuxrender",
    };

    int? _pid;
    DateTimeOffset _since;

    public int? Update(WindowFacts? foreground, DateTimeOffset now)
    {
        if (foreground is not { } w || IsExcluded(w.Exe)
            || !(InGameLibrary(w.Path) ? w.GpuPct >= MinLibraryGpuPct : w.CoversMonitor && w.GpuPct >= MinGpuPct))
        {
            _pid = null;
            return null;
        }
        if (_pid != w.Pid)
        {
            (_pid, _since) = (w.Pid, now);
            return null;
        }
        return now - _since >= ConfirmAfter ? w.Pid : null;
    }

    public static string DisplayName(string name, string? exe)
    {
        bool Named(string s) => name.Trim().Equals(s, StringComparison.OrdinalIgnoreCase);
        bool Runs(string s) => string.Equals(exe, s, StringComparison.OrdinalIgnoreCase);
        if (Named("dota 2 beta") || Runs("dota2.exe")) return "Dota 2";
        // CS2 still lives in the folder of CS:GO
        if (Runs("cs2.exe") || Named("Counter-Strike Global Offensive") && !Runs("csgo.exe")) return "Counter-Strike 2";
        return name;
    }

    /// <summary>A Java game runs in the shared Java program, whose own name says nothing: its window does.</summary>
    public static string? JavaGame(string exe, string title) =>
        !exe.Equals("javaw.exe", StringComparison.OrdinalIgnoreCase) && !exe.Equals("java.exe", StringComparison.OrdinalIgnoreCase)
        || string.IsNullOrWhiteSpace(title) ? null
            : title.StartsWith("Minecraft", StringComparison.OrdinalIgnoreCase) ? "Minecraft" : title.Trim();

    public static bool InGameLibrary(string? path) => LibraryFolder(path) is not null;

    /// <summary>Папка игры внутри библиотеки: "…\steamapps\common\Dota 2\game\…" → "Dota 2".</summary>
    public static string? LibraryFolder(string? path)
    {
        if (path is null) return null;
        foreach (var l in Libraries)
        {
            int at = path.IndexOf(l, StringComparison.OrdinalIgnoreCase);
            if (at >= 0 && path[(at + l.Length)..].Split('\\')[0] is { Length: > 0 } folder) return folder;
        }
        return null;
    }

    public static bool IsExcluded(string exe)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(exe);
        return Excluded.Contains(name) || name.Contains("launcher", StringComparison.OrdinalIgnoreCase) || ProtectedNames.IsUtility(name);
    }
}
