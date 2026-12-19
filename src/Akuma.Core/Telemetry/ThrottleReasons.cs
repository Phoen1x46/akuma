namespace Akuma.Core.Telemetry;

/// <summary>NVML clock throttle reasons that actually cost FPS, in plain Russian.</summary>
public static class ThrottleReasons
{
    private static readonly (ulong Bit, string Text)[] Known =
    [
        (0x4, "Лимит мощности"),            // SW power cap
        (0x8, "Аппаратное замедление"),     // HW slowdown
        (0x20, "Лимит температуры"),        // SW thermal slowdown
        (0x40, "Перегрев"),                 // HW thermal slowdown
        (0x80, "Аварийное снижение питания"), // HW power brake
    ];

    public static IReadOnlyList<string> Decode(ulong mask)
    {
        // NVML raises "HW slowdown" together with overheat / power brake: show the concrete cause only
        if ((mask & (0x40 | 0x80)) != 0) mask &= ~0x8UL;
        return Known.Where(k => (mask & k.Bit) != 0).Select(k => k.Text).ToArray();
    }
}
