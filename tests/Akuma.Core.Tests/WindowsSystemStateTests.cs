using Akuma.Core.Tweaks;
using Microsoft.Win32;

namespace Akuma.Core.Tests;

/// <summary>Safe checks on the real system: writes only to a throwaway HKCU key, services and tasks are only read.</summary>
public sealed class WindowsSystemStateTests : IDisposable
{
    readonly string _sub = @"Software\Akuma\Test-" + Guid.NewGuid().ToString("N");
    string Sandbox => @"HKCU\" + _sub;
    readonly WindowsSystemState _s = new();

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_sub, throwOnMissingSubKey: false);
        using var akuma = Registry.CurrentUser.OpenSubKey(@"Software\Akuma", writable: true);
        if (akuma is not null && akuma.SubKeyCount == 0 && akuma.ValueCount == 0) Registry.CurrentUser.DeleteSubKey(@"Software\Akuma", false);
    }

    [Fact]
    public void Registry_dword_roundtrip_and_delete()
    {
        var a = new RegistryAction(Sandbox, "V", RegKind.Dword, "0", null);
        Assert.Null(_s.Read(a).Value);
        _s.Write(a, new(true, "5"));
        Assert.Equal("5", _s.Read(a).Value);
        using (var k = Registry.CurrentUser.OpenSubKey(_sub)) Assert.Equal(RegistryValueKind.DWord, k!.GetValueKind("V"));
        _s.Write(a, new(true, null));
        Assert.Null(_s.Read(a).Value);
    }

    [Fact]
    public void Registry_string_roundtrip()
    {
        var a = new RegistryAction(Sandbox, "S", RegKind.String, "SwapEffectUpgradeEnable=1;", null);
        _s.Write(a, new(true, "SwapEffectUpgradeEnable=1;"));
        Assert.Equal("SwapEffectUpgradeEnable=1;", _s.Read(a).Value);
    }

    [Fact]
    public void Reads_a_real_service()
    {
        var st = _s.Read(new ServiceAction("EventLog", StartMode.Automatic, StartMode.Automatic));
        Assert.True(st.Exists);
        Assert.Equal("Automatic", st.Value);
        Assert.True(st.Running);
    }

    [Fact]
    public void Missing_service_and_task()
    {
        Assert.False(_s.Read(new ServiceAction("akuma-nope", StartMode.Disabled, StartMode.Manual)).Exists);
        Assert.False(_s.Read(new TaskAction(@"\Akuma\nope", false, true)).Exists);
    }

    [Fact]
    public void Reads_a_real_task() =>
        Assert.True(_s.Read(new TaskAction(@"\Microsoft\Windows\Defrag\ScheduledDefrag", true, true)).Exists);

    [Fact]
    public void List_item_changes_only_its_own_part()
    {
        // DirectXUserGlobalSettings holds several settings in one string: the others must survive
        var whole = new RegistryAction(Sandbox, "G", RegKind.String, "", null);
        var item = new RegistryAction(Sandbox, "G", RegKind.String, "1", null, Item: "SwapEffectUpgradeEnable");
        _s.Write(whole, new(true, "VRROptimizeEnable=1;"));

        Assert.Null(_s.Read(item).Value);
        _s.Write(item, new(true, "1"));
        Assert.Equal("1", _s.Read(item).Value);
        Assert.Equal("VRROptimizeEnable=1;SwapEffectUpgradeEnable=1;", _s.Read(whole).Value);

        _s.Write(item, new(true, null));
        Assert.Equal("VRROptimizeEnable=1;", _s.Read(whole).Value);
    }

    [Fact]
    public void Last_list_item_removed_deletes_the_value()
    {
        var item = new RegistryAction(Sandbox, "G", RegKind.String, "1", null, Item: "SwapEffectUpgradeEnable");
        _s.Write(item, new(true, "1"));
        _s.Write(item, new(true, null));
        Assert.Null(_s.Read(new RegistryAction(Sandbox, "G", RegKind.String, "", null)).Value);
    }

    [Fact]
    public void Dword_action_on_a_value_of_another_kind_is_refused_on_read()
    {
        // reading happens before anything is changed: a REG_SZ or REG_BINARY value is not silently retyped
        var d = new RegistryAction(Sandbox, "K", RegKind.Dword, "0", null);
        _s.Write(new RegistryAction(Sandbox, "K", RegKind.String, "", null), new(true, "1"));
        Assert.Throws<InvalidOperationException>(() => _s.Read(d));
    }

    [Fact]
    public void List_item_keeps_other_segments_as_they_were()
    {
        var whole = new RegistryAction(Sandbox, "L", RegKind.String, "", null);
        var item = new RegistryAction(Sandbox, "L", RegKind.String, "1", null, Item: "SwapEffectUpgradeEnable");
        _s.Write(whole, new(true, "Odd;A=1; SwapEffectUpgradeEnable=0;B=2"));
        _s.Write(item, new(true, "1"));
        Assert.Equal("Odd;A=1; SwapEffectUpgradeEnable=1;B=2", _s.Read(whole).Value);
        _s.Write(item, new(true, "0"));
        Assert.Equal("Odd;A=1; SwapEffectUpgradeEnable=0;B=2", _s.Read(whole).Value);
    }
}
