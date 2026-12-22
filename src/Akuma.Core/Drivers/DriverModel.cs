namespace Akuma.Core.Drivers;

/// <summary>One device and its driver. Id = PNPDeviceID; Problem = ConfigManagerErrorCode (0 — all is well).</summary>
public sealed record DeviceDriver(
    string Id, string Name, string Class, string? Provider, string? Version, DateTime? Date, string? Inf, string[] HardwareIds, int Problem,
    string[]? CompatibleIds = null);

/// <summary>A driver Windows Update offers. Id = UpdateID; DeviceId — the device it is for, when known.</summary>
public sealed record DriverUpdate(
    string Id, string Title, string? Class, string? Manufacturer, DateTime? Date, string? HardwareId, long Bytes, string? DeviceId,
    string? Provider = null);

/// <summary>The newest Game Ready driver on NVIDIA's site for this card.</summary>
public sealed record NvidiaDriver(string Version, DateTime? Date, string Url, string? Size, string? Details);

/// <summary>Russian words for device classes, problem codes and driver age.</summary>
public static class DriverText
{
    static readonly Dictionary<string, string> Classes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DISPLAY"] = "Видеокарты", ["NET"] = "Сеть", ["MEDIA"] = "Звук", ["AUDIOENDPOINT"] = "Звук", ["AUDIOPROCESSINGOBJECT"] = "Звук",
        ["SOFTWARECOMPONENT"] = "Программные компоненты", ["BLUETOOTH"] = "Bluetooth",
        ["USB"] = "USB", ["USBDEVICE"] = "USB", ["SCSIADAPTER"] = "Накопители и контроллеры", ["HDC"] = "Накопители и контроллеры",
        ["DISKDRIVE"] = "Накопители и контроллеры", ["MONITOR"] = "Мониторы", ["HIDCLASS"] = "Устройства ввода",
        ["KEYBOARD"] = "Устройства ввода", ["MOUSE"] = "Устройства ввода", ["SYSTEM"] = "Системные устройства",
        ["PROCESSOR"] = "Процессор", ["FIRMWARE"] = "Прошивка", ["CAMERA"] = "Камеры", ["IMAGE"] = "Камеры", ["PRINTER"] = "Принтеры",
    };

    public static string ClassTitle(string cls) => Classes.GetValueOrDefault(cls ?? "", "Другое");

    /// <summary>ConfigManagerErrorCode 22 = disabled (usually on purpose), 45 = not plugged in now: nothing to fix.</summary>
    public static bool IsOff(int code) => code is 22 or 45;

    public static string? Problem(int code) => code switch
    {
        0 => null,
        1 => "Устройство настроено неправильно",
        3 => "Драйвер повреждён или не хватает памяти",
        10 => "Устройство не запускается",
        14 => "Нужна перезагрузка",
        18 => "Драйвер нужно переустановить",
        22 => "Устройство отключено",
        24 => "Устройство не найдено или отключено от ПК",
        28 => "Драйвер не установлен",
        31 => "Windows не может загрузить драйвер",
        43 => "Windows остановила устройство: оно сообщило об ошибке",
        45 => "Устройство сейчас не подключено",
        52 => "Подпись драйвера не прошла проверку",
        _ => $"Ошибка устройства (код {code})",
    };

    /// <summary>«новый», «3 месяца», «1 год», «6 лет».</summary>
    public static string Age(DateTime? date, DateTime now)
    {
        if (date is not { } d) return "";
        int days = (int)(now - d).TotalDays;
        if (days >= 365) return Count(days / 365, "год", "года", "лет");
        if (days >= 30) return Count(days / 30, "месяц", "месяца", "месяцев");
        return "новый";
    }

    static string Count(int n, string one, string few, string many) =>
        $"{n} {(n % 10 == 1 && n % 100 != 11 ? one : n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 ? few : many)}";
}
