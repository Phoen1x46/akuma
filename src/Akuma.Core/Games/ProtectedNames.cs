namespace Akuma.Core.Games;

public static class ProtectedNames
{
    /// <summary>Suggested rules: the starting list for everyone. The user may edit or remove them.</summary>
    public static string[] Defaults => ["*vpn*", "*wireguard*", "*amneziawg*", "*zapret*", "happ", "happd", "happservice", "winws", "tun2socks", "xray", "sing-box", "v2ray", "ck-client"];
    /// <summary>Rules that cannot be removed. Empty in the public build; a personal build (-p:PersonalGuards=true) locks its owner's VPN tools.</summary>
#if PERSONAL_GUARDS
    public static string[] Locked => ["*vpn*", "*amneziawg*", "*zapret*", "happ", "happd", "happservice", "winws", "amneziavpn", "vpn-lock", "vpn-замок", "amneziawgtunnel"];
#else
    public static string[] Locked => [];
#endif
    private sealed record Rules(string[] Names, HashSet<string> Exact, string[] Parts);
    private static readonly Rules BuiltIn = Parse(Defaults);
    private static readonly Rules Fixed = Parse(Locked);
    private static volatile Rules _rules = BuiltIn;
    public static string[] Current => [.. _rules.Names];

    static Rules Parse(string[] names)
    {
        if (names is null || names.Length > 160) throw new InvalidOperationException("Допускается до 160 правил.");
        var result = new List<string>();
        foreach (var value in names)
        {
            var n = (value ?? "").Trim().ToLowerInvariant();
            if (n.EndsWith(".exe")) n = n[..^4];
            var part = n.StartsWith('*') && n.EndsWith('*') && n.Length > 2;
            string word = part ? n[1..^1] : n;
            if (word.Length is 0 or > 100 || word.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || word.Trim() != word)
                throw new InvalidOperationException("Введи имя программы, например discord.exe или *vpn*.");
            if (!result.Contains(n)) result.Add(n);
        }
        return new(result.ToArray(), result.Where(n => !n.StartsWith('*')).ToHashSet(),
            result.Where(n => n.StartsWith('*')).Select(n => n[1..^1]).ToArray());
    }

    /// <summary>
    /// No file: the suggested rules. A list the user saved — even an empty one — is their choice and is kept.
    /// A damaged file must not silently drop the protection: fall back to the suggested rules and report it.
    /// </summary>
    public static void Load(string path)
    {
        _rules = BuiltIn;
        if (!File.Exists(path)) return;
        try { _rules = Parse(System.Text.Json.JsonSerializer.Deserialize<string[]>(File.ReadAllText(path)) ?? Defaults); }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException)
        {
            throw new InvalidOperationException("Файл правил защиты повреждён — действуют стандартные правила.", ex);
        }
    }

    public static string[] Save(string path, string[] names)
    {
        var rules = Parse(names);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".new", System.Text.Json.JsonSerializer.Serialize(rules.Names));
        File.Move(path + ".new", path, true);
        _rules = rules;
        return Current;
    }

    public static bool IsProtected(string name) => Matches(name, Fixed) || Matches(name, _rules);
    internal static bool IsUtility(string name) => Matches(name, BuiltIn);

    private static bool Matches(string name, Rules rules)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var n = name.Trim().ToLowerInvariant();
        if (n.EndsWith(".exe")) n = n[..^4];
        return rules.Exact.Contains(n) || rules.Parts.Any(n.Contains);
    }

    /// <summary>Путь, где защищена хотя бы одна часть — папка или файл: C:\Program Files\AmneziaVPN\tun2socks.exe.</summary>
    public static bool IsProtectedPath(string? path) => IsProtectedCommand(path);

    /// <summary>
    /// Целая командная строка: каждая папка, файл и слово, с раскрытыми переменными среды и короткими именами (AMNEZI~1).
    /// «wscript.exe "C:\Program Files\VPN-Lock\start.vbs"» защищена, хотя запускаемая программа — wscript.
    /// </summary>
    public static bool IsProtectedCommand(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return false;
        var c = Environment.ExpandEnvironmentVariables(command);
        return c.Split(['\\', '/', '"'], StringSplitOptions.RemoveEmptyEntries).Any(IsProtected)
            || Words(c).Any(IsProtected)
            // «C:\Apps\My Tunnel.exe --min» without quotes: the name with a space ends at .exe, not at the space
            || Background.CommandLine.ExePath(c) is { } exe && IsProtected(Path.GetFileName(exe)) || c.Contains('~') && Words(LongNames(c)).Any(IsProtected);
    }

    static readonly char[] Separators = ['\\', '/', '"', ' ', '\t', ',', ';', '='];

    static IEnumerable<string> Words(string c) =>
        c.Split(Separators, StringSplitOptions.RemoveEmptyEntries).SelectMany(w => new[] { w, Path.GetFileNameWithoutExtension(w) });

    static string LongNames(string c) =>
        string.Join(" ", c.Split('"', ' ').Where(p => p.Contains('~')).Select(p =>
        {
            var buffer = new System.Text.StringBuilder(1024);
            return GetLongPathNameW(p, buffer, buffer.Capacity) > 0 ? buffer.ToString() : p;
        }));

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int GetLongPathNameW(string shortPath, System.Text.StringBuilder longPath, int size);

    /// <summary>Службы, от которых зависят VPN, VPN-замок и zapret: брандмауэр, фильтры, туннельные драйверы.</summary>
    static readonly HashSet<string> VpnDependencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "bits", "wuauserv", "dosvc", "cryptsvc", "trustedinstaller", "usosvc", "bfe", "mpssvc", "iphlpsvc", "nsi", "dnscache", "dhcp", "rasman", "windivert", "windivert14", "wintun", "tap0901", "tapwindows6",
    };

    /// <summary>Службу нельзя останавливать или отключать: защищённая программа или то, без чего она не работает.</summary>
    public static bool IsProtectedService(string name) => IsProtected(name) || VpnDependencies.Contains(name.Trim());

    /// <summary>
    /// Имя процесса для показа: помощник из папки защищённой программы получает её имя — «AmneziaVPN (devcon)»,
    /// поэтому и он считается защищённым.
    /// </summary>
    public static string Label(string name, string? path)
    {
        if (path is null || IsProtected(name)) return name;
        var folder = path.Split('\\', '/').SkipLast(1).FirstOrDefault(IsProtected);
        return folder is null ? name : $"{folder} ({name})";
    }
}
