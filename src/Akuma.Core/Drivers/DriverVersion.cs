namespace Akuma.Core.Drivers;

public static class DriverVersion
{
    /// <summary>
    /// Windows shows an NVIDIA driver as 32.0.16.2147; NVIDIA calls it 621.47 — the last five digits of the last two parts.
    /// </summary>
    public static string? NvidiaVersion(string? wmi)
    {
        var parts = wmi?.Split('.');
        if (parts is not { Length: >= 4 } || !parts.All(p => p.Length > 0 && p.All(char.IsAsciiDigit))) return null;
        var digits = parts[^2] + parts[^1].PadLeft(4, '0');
        if (digits.Length < 5) return null;
        var five = digits[^5..];
        return $"{int.Parse(five[..3])}.{five[3..]}";
    }

    /// <summary>Numeric, part by part: 9.1 &lt; 10.0, 1.2 &lt; 1.2.1.</summary>
    public static int Compare(string a, string b)
    {
        var x = a.Split('.');
        var y = b.Split('.');
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            long p = i < x.Length && long.TryParse(x[i], out var u) ? u : 0;
            long q = i < y.Length && long.TryParse(y[i], out var v) ? v : 0;
            if (p != q) return p.CompareTo(q);
        }
        return x.Length.CompareTo(y.Length);
    }
}
