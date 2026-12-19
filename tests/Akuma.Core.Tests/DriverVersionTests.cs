using Akuma.Core.Drivers;

namespace Akuma.Core.Tests;

public sealed class DriverVersionTests
{
    [Theory]
    [InlineData("32.0.16.2147", "621.47")]
    [InlineData("31.0.15.5222", "552.22")]
    [InlineData("10.0.1", null)]
    [InlineData(null, null)]
    [InlineData("abc", null)]
    public void Nvidia_version_from_windows_version(string? wmi, string? expected) =>
        Assert.Equal(expected, DriverVersion.NvidiaVersion(wmi));

    [Theory]
    [InlineData("621.47", "572.16", 1)]
    [InlineData("572.16", "572.16", 0)]
    [InlineData("9.1", "10.0", -1)]
    [InlineData("1.2", "1.2.1", -1)]
    public void Compare_is_numeric(string a, string b, int sign) =>
        Assert.Equal(sign, Math.Sign(DriverVersion.Compare(a, b)));
}

public sealed class DriverTextTests
{
    static readonly DateTime Now = new(2026, 12, 9);

    [Theory]
    [InlineData("DISPLAY", "Видеокарты")]
    [InlineData("NET", "Сеть")]
    [InlineData("MEDIA", "Звук")]
    [InlineData("BLUETOOTH", "Bluetooth")]
    [InlineData("USB", "USB")]
    [InlineData("SCSIADAPTER", "Накопители и контроллеры")]
    [InlineData("HDC", "Накопители и контроллеры")]
    [InlineData("MONITOR", "Мониторы")]
    [InlineData("HIDCLASS", "Устройства ввода")]
    [InlineData("KEYBOARD", "Устройства ввода")]
    [InlineData("MOUSE", "Устройства ввода")]
    [InlineData("SYSTEM", "Системные устройства")]
    [InlineData("AUDIOPROCESSINGOBJECT", "Звук")]
    [InlineData("SOFTWARECOMPONENT", "Программные компоненты")]
    [InlineData("WHATEVER", "Другое")]
    [InlineData("", "Другое")]
    public void Class_titles(string cls, string title) => Assert.Equal(title, DriverText.ClassTitle(cls));

    [Theory]
    [InlineData(22, "Устройство отключено")]
    [InlineData(28, "Драйвер не установлен")]
    [InlineData(43, "Windows остановила устройство: оно сообщило об ошибке")]
    [InlineData(10, "Устройство не запускается")]
    [InlineData(1, "Устройство настроено неправильно")]
    [InlineData(99, "Ошибка устройства (код 99)")]
    public void Problem_texts(int code, string text) => Assert.Equal(text, DriverText.Problem(code));

    [Fact]
    public void No_problem_is_null() => Assert.Null(DriverText.Problem(0));

    [Theory]
    [InlineData(400, "1 год")]
    [InlineData(3 * 365 + 10, "3 года")]
    [InlineData(6 * 365 + 10, "6 лет")]
    [InlineData(40, "1 месяц")]
    [InlineData(70, "2 месяца")]
    [InlineData(160, "5 месяцев")]
    [InlineData(5, "новый")]
    public void Age(int days, string text) => Assert.Equal(text, DriverText.Age(Now.AddDays(-days), Now));

    [Fact]
    public void Unknown_age_is_empty() => Assert.Equal("", DriverText.Age(null, Now));
}
