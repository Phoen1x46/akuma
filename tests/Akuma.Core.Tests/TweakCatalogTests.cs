using Akuma.Core.Games;
using Akuma.Core.Tweaks;

namespace Akuma.Core.Tests;

public class TweakCatalogTests
{
    [Fact]
    public void Ids_are_unique_and_texts_filled()
    {
        Assert.Equal(TweakCatalog.All.Count, TweakCatalog.All.Select(t => t.Id).Distinct().Count());
        Assert.All(TweakCatalog.All, t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Title));
            Assert.False(string.IsNullOrWhiteSpace(t.What));
            Assert.False(string.IsNullOrWhiteSpace(t.Effect));
            Assert.NotEmpty(t.Actions);
        });
    }

    [Fact]
    public void Catalog_has_26_tweaks_5_expert()
    {
        Assert.Equal(26, TweakCatalog.All.Count);
        Assert.Equal(5, TweakCatalog.All.Count(t => t.Expert));
    }

    [Fact]
    public void Nothing_touches_protected() => Assert.All(TweakCatalog.All.SelectMany(t => t.Actions), a =>
    {
        if (a is ServiceAction s) Assert.False(ProtectedNames.IsProtectedService(s.Name));
        if (a is TaskAction k) Assert.False(ProtectedNames.IsProtected(k.Path));
        if (a is RegistryAction r) Assert.False(ProtectedNames.IsProtected(r.Path));
    });

    [Fact]
    public void Registry_paths_use_known_hives() =>
        Assert.All(TweakCatalog.All.SelectMany(t => t.Actions).OfType<RegistryAction>(), r => Assert.Matches(@"^HK(CU|LM)\\", r.Path));

    [Fact]
    public void Risky_tweaks_have_warnings() =>
        Assert.All(TweakCatalog.All.Where(t => t.Expert || t.Risk != Risk.Low), t => Assert.NotNull(t.Warning));

    [Fact]
    public void Action_keys_are_unique_within_a_tweak() =>
        Assert.All(TweakCatalog.All, t => Assert.Equal(t.Actions.Count, t.Actions.Select(a => a.Key).Distinct().Count()));

    [Theory]
    [InlineData(19045, "Professional", true)]
    [InlineData(22631, "Core", false)]
    [InlineData(22631, "Enterprise", true)]
    [InlineData(16299, "Professional", false)]
    [InlineData(22631, null, false)]
    public void NetworkPolicyDependsOnEdition(int build, string? edition, bool supported) =>
        Assert.Equal(supported, TweakCatalog.SupportsBandwidth(build, edition));

    [Fact]
    public void Win10_hides_win11_only()
    {
        Assert.DoesNotContain(TweakCatalog.For(10), t => t.Id == "windowed-flip");
        Assert.Contains(TweakCatalog.For(11), t => t.Id == "windowed-flip");
        Assert.Equal(24, TweakCatalog.For(10).Count());
    }

    [Fact]
    public void Admin_needed_only_outside_hkcu()
    {
        Assert.False(TweakCatalog.All.Single(t => t.Id == "ad-id-off").NeedsAdmin);
        Assert.True(TweakCatalog.All.Single(t => t.Id == "fast-startup-off").NeedsAdmin);
        Assert.True(TweakCatalog.All.Single(t => t.Id == "spooler-off").NeedsAdmin);
        // HKCU\Software\Policies is writable only by administrators (checked on a real PC)
        Assert.True(TweakCatalog.All.Single(t => t.Id == "start-web-off").NeedsAdmin);
        Assert.True(TweakCatalog.All.Single(t => t.Id == "recall-off").NeedsAdmin);
    }

    [Fact]
    public void Windowed_flip_touches_only_its_item()
    {
        var a = Assert.IsType<RegistryAction>(Assert.Single(TweakCatalog.All.Single(t => t.Id == "windowed-flip").Actions));
        Assert.Equal("SwapEffectUpgradeEnable", a.Item);
        Assert.Equal("1", a.Target);
    }
}
