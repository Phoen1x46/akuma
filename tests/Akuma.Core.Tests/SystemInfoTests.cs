using Akuma.Core.SystemInfo;

namespace Akuma.Core.Tests;

public class SystemInfoTests
{
    [Fact]
    public void PickGpu_skips_virtual_adapters()
    {
        var gpu = SystemInfoReader.PickGpu([
            ("Meta Virtual Monitor", 0UL),
            ("NVIDIA GeForce RTX 3070 Ti", 8UL << 30),
            ("Microsoft Basic Display Adapter", 16UL << 30),
        ]);
        Assert.Equal("NVIDIA GeForce RTX 3070 Ti", gpu);
    }

    [Fact]
    public void PickGpu_prefers_more_memory_on_hybrid_laptops()
    {
        var gpu = SystemInfoReader.PickGpu([
            ("Intel(R) UHD Graphics", 1UL << 30),
            ("NVIDIA GeForce RTX 4060 Laptop GPU", 8UL << 30),
        ]);
        Assert.Equal("NVIDIA GeForce RTX 4060 Laptop GPU", gpu);
    }

    [Fact]
    public void PickGpu_without_real_adapters_is_no_data()
    {
        Assert.Equal("нет данных", SystemInfoReader.PickGpu([("Meta Virtual Monitor", 0UL)]));
    }

    [Theory]
    [InlineData("Microsoft Windows 11 Pro", "26300", "Windows 11 Pro (26300)")]
    [InlineData("Microsoft Windows 10 Home ", "19045", "Windows 10 Home (19045)")]
    [InlineData("Майкрософт Windows 11 Pro", "26300", "Windows 11 Pro (26300)")]
    [InlineData("", "", "нет данных")]
    public void FormatOs(string caption, string build, string expected)
    {
        Assert.Equal(expected, SystemInfoReader.FormatOs(caption, build));
    }
}
