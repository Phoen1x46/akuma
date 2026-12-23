using Akuma.Core.Background;
using Akuma.Core.Tweaks;

namespace Akuma.Core.Tests;

public class ThirdPartyServicesTests
{
    static ServiceEntry Svc(string name, string image, StartMode mode = StartMode.Automatic) => new(name, name, null, image, mode);

    [Fact]
    public void Program_files_service_is_third_party() =>
        Assert.True(ThirdPartyServices.IsThirdParty(@"""C:\Program Files\Steam\steamservice.exe"" /RunAsService", @"C:\Windows"));

    [Fact]
    public void Windows_services_are_not() =>
        Assert.False(ThirdPartyServices.IsThirdParty(@"C:\Windows\system32\svchost.exe -k netsvcs", @"C:\Windows"));

    [Fact]
    public void System_root_variable_is_windows() =>
        Assert.False(ThirdPartyServices.IsThirdParty(@"%SystemRoot%\System32\spoolsv.exe", Environment.GetFolderPath(Environment.SpecialFolder.Windows)));

    [Fact]
    public void Relative_and_system_root_paths_are_windows()
    {
        Assert.False(ThirdPartyServices.IsThirdParty(@"system32\DriverStore\x.exe", @"C:\Windows"));
        Assert.False(ThirdPartyServices.IsThirdParty(@"\SystemRoot\System32\y.exe", @"C:\Windows"));
    }

    [Fact]
    public void Manual_service_shows_only_when_akuma_changed_it()
    {
        var s = Svc("Google Update", @"C:\Program Files\Google\Update\GoogleUpdate.exe", StartMode.Manual);
        Assert.False(ThirdPartyServices.Shown(s, inJournal: false, @"C:\Windows"));
        Assert.True(ThirdPartyServices.Shown(s, inJournal: true, @"C:\Windows"));
        Assert.True(ThirdPartyServices.Shown(s with { Mode = StartMode.AutomaticDelayed }, inJournal: false, @"C:\Windows"));
    }

    [Fact]
    public void Microsoft_services_outside_windows_are_not_listed()
    {
        // Defender lives in ProgramData, WSL in Program Files: still Microsoft's, not a program's updater
        var defender = new ServiceEntry("WinDefend", "Defender", null,
            @"""C:\ProgramData\Microsoft\Windows Defender\Platform\4.18\MsMpEng.exe""", StartMode.Automatic, "Microsoft Corporation");
        Assert.False(ThirdPartyServices.Shown(defender, inJournal: false, @"C:\Windows"));
        Assert.True(ThirdPartyServices.Shown(defender with { Publisher = "ASUSTeK COMPUTER INC." }, inJournal: false, @"C:\Windows"));
    }

    [Fact]
    public void Vpn_services_are_protected()
    {
        Assert.True(ThirdPartyServices.IsProtected(Svc("AmneziaVPN-service", @"C:\Program Files\AmneziaVPN\AmneziaVPN-service.exe")));
        Assert.True(ThirdPartyServices.IsProtected(Svc("SomeHelper", @"""C:\Program Files\Happ\happd.exe"" run")));
        Assert.False(ThirdPartyServices.IsProtected(Svc("Steam Client Service", @"C:\Program Files\Steam\steamservice.exe")));
    }

    [Fact]
    public void Tweak_sets_manual_and_returns_automatic()
    {
        var t = ThirdPartyServices.ToTweak(Svc("gupdate", @"C:\G\g.exe"));
        Assert.Equal("service:gupdate", t.Id);
        Assert.Equal(Restart.Reboot, t.Restart);
        Assert.Equal(new ServiceAction("gupdate", StartMode.Manual, StartMode.Automatic, @"C:\G\g.exe"), Assert.Single(t.Actions));
    }

    [Theory]
    [InlineData("TracSrvWrapper", "Check Point Endpoint Security VPN", @"C:\Program Files (x86)\CheckPoint\TracSrvWrapper.exe", true)]
    [InlineData("tunnel", "Мой VPN", @"C:\Tools\nssm.exe", true)]
    [InlineData("gupdate", "Google Update", @"C:\G\g.exe", false)]
    public void The_shown_title_is_checked_against_the_protection_list(string name, string title, string image, bool expected) =>
        Assert.Equal(expected, ThirdPartyServices.IsProtected(new ServiceEntry(name, title, null, image, StartMode.Automatic)));
}

/// <summary>Read-only look at this PC.</summary>
public class BackgroundReadSmokeTests
{
    [Fact]
    public void Reads_startup_and_services_of_this_pc()
    {
        var startup = Akuma.Core.Background.WindowsStartup.Read();
        Assert.All(startup, e => Assert.False(string.IsNullOrEmpty(e.Id)));
        Assert.Equal(startup.Count, startup.Select(e => e.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var services = ThirdPartyServices.Read();
        Assert.NotEmpty(services);
        Assert.DoesNotContain(services, s => ThirdPartyServices.Shown(s, false, windows) && s.Name.Equals("Spooler", StringComparison.OrdinalIgnoreCase));
    }
}
