using System.Runtime.InteropServices;
using Akuma.Core.Nvidia;

namespace Akuma.Core.Tests;

public sealed class NvApiTests
{
    [Fact]
    public void Struct_sizes_match_sdk()
    {
        Assert.Equal(4116, Marshal.SizeOf<NvApi.Profile>());
        Assert.Equal(12320, Marshal.SizeOf<NvApi.Setting>());
        Assert.Equal(20492, Marshal.SizeOf<NvApi.App>());
        Assert.Equal(0x10000u | 4116, NvApi.ProfileVersion);
        Assert.Equal(0x10000u | 12320, NvApi.SettingVersion);
        Assert.Equal(0x40000u | 20492, NvApi.AppVersion);
    }

    [Theory]
    [InlineData(-137, "Нужны права администратора")]
    [InlineData(-6, "Видеокарта NVIDIA не найдена")]
    [InlineData(-2, "Видеокарта NVIDIA не найдена")]
    [InlineData(-163, "Профиль не найден")]
    [InlineData(-164, "Профиль с таким именем уже есть")]
    [InlineData(-167, "Эта программа уже есть в другом профиле")]
    [InlineData(-1, "Драйвер NVIDIA ответил ошибкой (код -1)")]
    public void Status_in_russian(int status, string text)
    {
        Assert.Equal(text, NvApi.Say(status));
        Assert.Equal(text, new NvApiException(status, "X").Message);
    }

    [Fact]
    public void Reads_this_pc() // read-only: nothing is written, the session is never saved
    {
        if (!File.Exists(Path.Combine(Environment.SystemDirectory, "nvapi64.dll"))) return;
        using var drs = NvDrs.Open();
        var global = drs.GlobalProfile();
        Assert.False(string.IsNullOrWhiteSpace(global));
        Assert.NotNull(drs.Find(global));
        Assert.True(drs.Profiles().Count > 100);
        Assert.True(drs.Available().Count > 50);
        Assert.Equal(5u, drs.DefaultValue(0x1057EB71)); // PREFERRED_PSTATE_DEFAULT = OPTIMAL_POWER
        Assert.Equal(0x60925292u, drs.DefaultValue(0x00A879CF)); // VSYNCMODE_DEFAULT = PASSIVE
        if (drs.Get(global, 0x1057EB71) is { } power) Assert.Equal(DrsType.Dword, power.Type); // only when someone set it
        Assert.Null(drs.FindByExe("akuma-no-such-game-" + Guid.NewGuid().ToString("N") + ".exe"));
    }
}
