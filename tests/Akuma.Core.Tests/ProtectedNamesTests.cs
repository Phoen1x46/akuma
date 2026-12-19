using Akuma.Core.Games;

namespace Akuma.Core.Tests;

public class ProtectedNamesTests
{
    [Theory]
    [InlineData("AmneziaVPN")]
    [InlineData("AmneziaVPN.exe")]
    [InlineData("AmneziaVPN-service")]
    [InlineData("AmneziaWGTunnel$AmneziaVPN")]
    [InlineData("VPN-Lock")]
    [InlineData("vpn-lock.exe")]
    [InlineData("HappService")]
    [InlineData("happd")]
    [InlineData("winws")]
    [InlineData("zapret")]
    [InlineData("OpenVPNService")]
    [InlineData("WireGuardManager")]
    [InlineData("SomeVpnClient")]
    [InlineData("tun2socks")]
    [InlineData("xray.exe")]
    [InlineData("sing-box")]
    public void Protected(string name) => Assert.True(ProtectedNames.IsProtected(name));

    [Theory]
    [InlineData("steam")]
    [InlineData("chrome.exe")]
    [InlineData("Discord")]
    [InlineData("MsMpEng")]
    [InlineData("")]
    public void Not_protected(string name) => Assert.False(ProtectedNames.IsProtected(name));

    [Fact]
    public void Helper_inside_a_protected_folder_is_labelled_and_protected()
    {
        var label = ProtectedNames.Label("devcon", @"C:\Program Files\AmneziaVPN\devcon.exe");
        Assert.Equal("AmneziaVPN (devcon)", label);
        Assert.True(ProtectedNames.IsProtected(label));
    }

    [Fact]
    public void Zapret_folder_counts()
    {
        Assert.True(ProtectedNames.IsProtected(ProtectedNames.Label("helper", @"D:\tools\zapret-discord\bin\helper.exe")));
    }

    [Theory]
    [InlineData("chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe")]
    [InlineData("game", null)]
    public void Ordinary_process_keeps_its_name(string name, string? path) => Assert.Equal(name, ProtectedNames.Label(name, path));

    [Theory]
    [InlineData("BFE")]
    [InlineData("MpsSvc")]
    [InlineData("WinDivert")]
    [InlineData("AmneziaVPN-service")]
    [InlineData("HappService")]
    [InlineData("Wintun")]
    public void Vpn_dependencies_are_protected(string name) => Assert.True(ProtectedNames.IsProtectedService(name));

    [Fact]
    public void Ordinary_service_is_not() => Assert.False(ProtectedNames.IsProtectedService("Spooler"));

    [Theory]
    [InlineData(@"C:\Program Files\AmneziaVPN\tun2socks.exe", true)]
    [InlineData(@"C:\Program Files\VPN-Lock\VPN-Lock.exe", true)]
    [InlineData(@"C:\Program Files\Steam\steam.exe", false)]
    [InlineData(null, false)]
    public void Protected_path(string? path, bool expected) => Assert.Equal(expected, ProtectedNames.IsProtectedPath(path));
}
