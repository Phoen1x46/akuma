namespace Akuma.Core.Games;

/// <summary>Окно переднего плана: процесс, путь к exe, закрывает ли окно весь монитор, загрузка 3D-движка видеокарты этим процессом.</summary>
public sealed record WindowFacts(int Pid, string Exe, string? Path, string Title, bool CoversMonitor, double GpuPct);

/// <summary>
/// Игра — процесс, который 5 с подряд держит окно на переднем плане, грузит видеокарту ≥ 15 % и либо закрывает весь
/// монитор, либо лежит в папке игровой библиотеки (Steam, Epic, Xbox и т. п.).
/// </summary>
public sealed class GameDetector
{
    public static readonly TimeSpan ConfirmAfter = TimeSpan.FromSeconds(5);
    const double MinGpuPct = 15;

    static readonly string[] Libraries =
    [
        @"\steamapps\common\", @"\epic games\", @"\xboxgames\", @"\riot games\", @"\battle.net\",
        @"\gog galaxy\games\", @"\ubisoft game launcher\games\", @"\ea games\",
    ];

    static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        "akuma", "msedgewebview2", "explorer", "dwm", "chrome", "msedge", "firefox", "opera", "brave", "browser",
        "obs64", "discord", "steamwebhelper", "vlc", "mpc-hc64", "potplayermini64", "applicationframehost",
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
        if (foreground is not { } w || IsExcluded(w.Exe) || w.GpuPct < MinGpuPct || !(w.CoversMonitor || InGameLibrary(w.Path)))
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

    public static string DisplayName(string name, string? exe) =>
        name.Trim().Equals("dota 2 beta", StringComparison.OrdinalIgnoreCase)
        || string.Equals(exe, "dota2.exe", StringComparison.OrdinalIgnoreCase) ? "Dota 2" : name;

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
        return Excluded.Contains(name) || ProtectedNames.IsUtility(name);
    }
}
