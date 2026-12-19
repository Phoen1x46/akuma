using System.Runtime.InteropServices;
using Akuma.Core.Drivers;

namespace Akuma.Core.Tests;

public sealed class DriverInventoryTests
{
    static DeviceDriver Dev(string name, string cls, string? provider, int problem = 0, string? inf = null, params string[] hw) =>
        new("PCI\\" + name, name, cls, provider, "1.0", null, inf, hw, problem);

    static DriverUpdate Upd(string? hw) => new("u1", "Realtek - Net", "Net", "Realtek", null, hw, 100, null);

    [Fact]
    public void Match_ignores_case()
    {
        var m = WindowsUpdateDrivers.Match([Dev("Net", "NET", "Realtek", 0, null, "PCI\\VEN_10EC&DEV_8125")], [Upd("pci\\ven_10ec&dev_8125")]);
        Assert.Equal("PCI\\Net", Assert.Single(m).DeviceId);
    }

    [Fact]
    public void Match_without_device_leaves_it_empty() =>
        Assert.Null(Assert.Single(WindowsUpdateDrivers.Match([Dev("A", "NET", "x", 0, null, "PCI\\A")], [Upd("PCI\\B")])).DeviceId);

    [Fact]
    public void Match_takes_the_first_device()
    {
        var m = WindowsUpdateDrivers.Match([Dev("One", "USB", "x", 0, null, "USB\\X"), Dev("Two", "USB", "x", 0, null, "USB\\X")], [Upd("USB\\X")]);
        Assert.Equal("PCI\\One", Assert.Single(m).DeviceId);
    }

    [Theory]
    [InlineData("SYSTEM", "Microsoft", 0, false)]
    [InlineData("NET", "Microsoft", 0, true)]
    [InlineData("DISPLAY", "Microsoft", 0, true)]
    [InlineData("MEDIA", "Microsoft", 0, true)]
    [InlineData("SYSTEM", "Realtek", 0, true)]
    [InlineData("SYSTEM", "Microsoft", 22, true)]
    [InlineData("", null, 0, false)] // Bluetooth profile entries without a driver of their own
    [InlineData("", null, 28, true)]
    public void Important(string cls, string? provider, int problem, bool important) =>
        Assert.Equal(important, DriverInventory.Important(Dev("X", cls, provider, problem)));

    [Theory]
    [InlineData("AmneziaWG Tunnel", "Microsoft", null)]
    [InlineData("Сетевой адаптер", "WireGuard LLC", null)]
    [InlineData("Сетевой адаптер", "x", "wintun.inf")]
    [InlineData("TAP-Windows Adapter V9", "TAP-Windows Provider V9", "oemvista.inf")]
    [InlineData("OpenVPN Data Channel Offload", "OpenVPN Inc.", null)]
    public void Vpn_adapters_are_protected(string name, string provider, string? inf) =>
        Assert.True(DriverInventory.IsProtected(Dev(name, "NET", provider, 0, inf)));

    static DriverUpdate Offer(string title, string? manufacturer = "Realtek", string? provider = null, string? hw = "PCI\\X") =>
        new("u", title, "Net", manufacturer, null, hw, 1, null, provider);

    [Theory]
    [InlineData("TAP-Windows Provider V9 - Net - 9.24.2.601", "x", null)]
    [InlineData("Some - Net - 1.0", "WireGuard LLC", null)]
    [InlineData("Some - Net - 1.0", "x", "Amnezia")]
    [InlineData("Wintun - Net - 0.14", "x", null)]
    [InlineData("OpenVPN Inc. - Net - 2.6", "x", null)]
    public void Vpn_offers_are_protected_by_their_own_words(string title, string manufacturer, string? provider) =>
        Assert.True(WindowsUpdateDrivers.IsProtected(Offer(title, manufacturer, provider), []));

    [Fact]
    public void Offer_for_a_protected_device_through_a_compatible_id_is_protected()
    {
        var vpn = Dev("Adapter", "NET", "Someone", 0, null, "ROOT\\NET\\0007") with { CompatibleIds = ["ROOT\\TAPOVPN"] };
        Assert.True(WindowsUpdateDrivers.IsProtected(Offer("Some - Net - 1.0", hw: "root\\tapovpn"), [vpn with { Name = "TAP-Windows Adapter V9" }]));
    }

    [Fact]
    public void Ordinary_offer_is_not_protected() =>
        Assert.False(WindowsUpdateDrivers.IsProtected(Offer("Realtek Semiconductor Corp. - Net - 10.70"),
            [Dev("Realtek", "NET", "Realtek", 0, null, "PCI\\X")]));

    [Fact]
    public void Match_falls_back_to_a_compatible_id()
    {
        var d = Dev("Pad", "HIDCLASS", "x", 0, null, "USB\\VID_1&PID_2") with { CompatibleIds = ["USB\\Class_03"] };
        Assert.Equal(d.Id, Assert.Single(WindowsUpdateDrivers.Match([d], [Upd("usb\\class_03")])).DeviceId);
    }

    [Fact]
    public void Ordinary_adapter_is_not_protected() =>
        Assert.False(DriverInventory.IsProtected(Dev("Realtek PCIe 2.5GbE", "NET", "Realtek", 0, "oem12.inf")));

    [Theory]
    [InlineData(unchecked((int)0x80070422), "Служба Windows Update отключена — включи её, чтобы искать драйверы")]
    [InlineData(unchecked((int)0x8024402C), "Нет связи с сервером Windows Update")]
    [InlineData(unchecked((int)0x80072EE7), "Нет связи с сервером Windows Update")]
    [InlineData(unchecked((int)0x80072EFD), "Нет связи с сервером Windows Update")]
    [InlineData(unchecked((int)0x80240044), "Нужны права администратора")]
    [InlineData(unchecked((int)0x80004005), "Windows Update не ответил (код 0x80004005)")]
    public void Windows_update_errors_in_russian(int hresult, string text) =>
        Assert.Equal(text, WindowsUpdateDrivers.Say(new COMException("x", hresult)));

    [Fact]
    public void Reads_this_pc() // read-only
    {
        var all = DriverInventory.Read();
        Assert.NotEmpty(all);
        Assert.Contains(all, d => d.Class.Equals("DISPLAY", StringComparison.OrdinalIgnoreCase));
    }
}
