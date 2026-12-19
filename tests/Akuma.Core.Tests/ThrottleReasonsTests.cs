using Akuma.Core.Telemetry;

namespace Akuma.Core.Tests;

public class ThrottleReasonsTests
{
    [Fact]
    public void Decode_power_and_thermal()
    {
        Assert.Equal(["Лимит мощности", "Лимит температуры"], ThrottleReasons.Decode(0x4 | 0x20));
    }

    [Fact]
    public void Decode_ignores_idle_and_unknown()
    {
        Assert.Empty(ThrottleReasons.Decode(0x1 | 0x10 | 0x100000));
    }

    [Fact]
    public void Decode_all_known_in_bit_order()
    {
        Assert.Equal(
            ["Лимит мощности", "Лимит температуры", "Перегрев", "Аварийное снижение питания"],
            ThrottleReasons.Decode(0x80 | 0x40 | 0x20 | 0x8 | 0x4));
    }

    [Fact]
    public void Hw_slowdown_alone_is_shown()
    {
        Assert.Equal(["Аппаратное замедление"], ThrottleReasons.Decode(0x8));
    }

    [Fact]
    public void Hw_slowdown_hidden_when_overheat_or_power_brake_explain_it()
    {
        // NVML sets 0x8 together with 0x40/0x80: one cause, one badge
        Assert.Equal(["Перегрев"], ThrottleReasons.Decode(0x8 | 0x40));
        Assert.Equal(["Аварийное снижение питания"], ThrottleReasons.Decode(0x8 | 0x80));
    }
}
