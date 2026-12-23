namespace Akuma.Core.Tweaks;

/// <summary>
/// Каталог твиков. Только то, что действительно что-то меняет (без мифов про HPET, TCP-ключи и приоритеты),
/// и ничего, что трогает VPN или службы, от которых VPN зависит (проверяется тестом).
/// </summary>
public static class TweakCatalog
{
    const string Hkcu = @"HKCU\Software\Microsoft\Windows\CurrentVersion";
    const string Policies = @"HKLM\SOFTWARE\Policies\Microsoft\Windows";

    static RegistryAction Dword(string path, string name, int target, int? def) =>
        new(path, name, RegKind.Dword, target.ToString(), def?.ToString());

    static RegistryAction Text(string path, string name, string target, string? def) =>
        new(path, name, RegKind.String, target, def);

    public static IReadOnlyList<Tweak> All { get; } =
    [
        // ── Игры ──
        new("gamedvr-off", TweakCategory.Games, Risk.Low, false, WinVer.Both, Restart.None,
            "Фоновая запись Xbox Game Bar",
            "Выключает постоянную запись последних минут игры, которую Windows ведёт на случай «сохранить клип».",
            "Видеокарта и диск не тратятся на запись в фоне — в тяжёлых сценах чуть больше FPS. Панель Win+G остаётся, но запись клипов через неё (Win+Alt+R) тоже выключится.",
            null,
            [Dword(@"HKCU\System\GameConfigStore", "GameDVR_Enabled", 0, 1),
             Dword($@"{Hkcu}\GameDVR", "AppCaptureEnabled", 0, null)]),

        new("hags-on", TweakCategory.Games, Risk.Low, false, WinVer.Both, Restart.Reboot,
            "Аппаратное планирование GPU",
            "Отдаёт очередь кадров видеокарте: она сама решает, что рисовать дальше, без посредничества процессора.",
            "Немного меньше задержка и нагрузка на процессор; без него не работает генерация кадров DLSS 3.",
            "Работает, только если видеокарта и драйвер это поддерживают.",
            [Dword(@"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, null)]),

        new("windowed-flip", TweakCategory.Games, Risk.Low, false, WinVer.Win11, Restart.None,
            "Оптимизация оконных игр",
            "Переводит старые игры (DirectX 10/11) в окне и в «окне без рамки» на современный способ вывода кадров.",
            "Задержка как в полноэкранном режиме, работает G-Sync/FreeSync в окне, Alt+Tab без чёрного экрана.",
            null,
            [new RegistryAction(@"HKCU\Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings", RegKind.String, "1", null,
                Item: "SwapEffectUpgradeEnable")]),

        new("mouse-accel-off", TweakCategory.Games, Risk.Low, false, WinVer.Both, Restart.SignOut,
            "Мышь без ускорения",
            "Выключает «Повышенную точность указателя»: курсор больше не ускоряется от резкого движения.",
            "Одинаковое движение руки — всегда одинаковый поворот прицела. Важно для шутеров.",
            null,
            [Text(@"HKCU\Control Panel\Mouse", "MouseSpeed", "0", "1"),
             Text(@"HKCU\Control Panel\Mouse", "MouseThreshold1", "0", "6"),
             Text(@"HKCU\Control Panel\Mouse", "MouseThreshold2", "0", "10")]),

        new("sticky-keys-off", TweakCategory.Games, Risk.Low, false, WinVer.Both, Restart.SignOut,
            "Залипание клавиш по Shift×5",
            "Отключает окно «Залипание клавиш», которое выскакивает после пяти нажатий Shift.",
            "Игра больше не сворачивается посреди боя из-за этого окна.",
            null,
            [Text(@"HKCU\Control Panel\Accessibility\StickyKeys", "Flags", "506", "510")]),

        // ── Система ──
        new("fast-startup-off", TweakCategory.System, Risk.Low, false, WinVer.Both, Restart.None,
            "Быстрый запуск",
            "Выключает гибридное выключение: «Завершение работы» больше не сохраняет ядро Windows на диск.",
            "Каждое включение — чистый старт: драйверы и память сбрасываются полностью. Включение на пару секунд дольше.",
            null,
            [Dword(@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0, 1)]),

        new("start-web-off", TweakCategory.System, Risk.Low, false, WinVer.Both, Restart.SignOut,
            "Интернет-поиск в «Пуске»",
            "Поиск в меню «Пуск» ищет только на компьютере, без подсказок Bing.",
            "Поиск отвечает быстрее и не отправляет набранное в интернет.",
            null,
            [Dword(@"HKCU\Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, null)]),

        new("update-reboot-off", TweakCategory.System, Risk.Low, false, WinVer.Both, Restart.None,
            "Перезагрузка после обновлений, пока ты в системе",
            "Просит Windows не перезагружать компьютер после установки обновлений по расписанию, пока ты вошёл в систему.",
            "Меньше шансов, что обновление оборвёт игру или загрузку ночью. Срочные обновления Windows может поставить и так.",
            null,
            [Dword($@"{Policies}\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", 1, null)]),

        new("startup-delay-off", TweakCategory.System, Risk.Low, false, WinVer.Both, Restart.None,
            "Пауза автозагрузки",
            "Убирает задержку, с которой Windows запускает программы автозагрузки после входа.",
            "Программы из автозагрузки готовы сразу после входа, а не через 10 секунд.",
            null,
            [Dword($@"{Hkcu}\Explorer\Serialize", "StartupDelayInMSec", 0, null)]),

        new("appraiser-off", TweakCategory.System, Risk.Medium, false, WinVer.Both, Restart.None,
            "Фоновая проверка совместимости",
            "Отключает задачи, которые время от времени сканируют все программы на совместимость и шлют отчёт.",
            "Пропадают внезапные минутные всплески нагрузки на процессор и диск — частая причина рывков.",
            "Windows может не предложить переход на новую версию сама.",
            [new TaskAction(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser", false, true),
             new TaskAction(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser Exp", false, true), // the name since Windows 11 25H2
             new TaskAction(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator", false, true)]),

        // ── Приватность ──
        new("telemetry-min", TweakCategory.Privacy, Risk.Low, false, WinVer.Both, Restart.None,
            "Телеметрия: минимум",
            "Оставляет Microsoft только обязательные данные о работе системы и выключает службы их сбора.",
            "Меньше фоновой работы и отправки данных; Windows и обновления работают как прежде.",
            "В программе Windows Insider новые сборки приходить перестанут.",
            [Dword($@"{Policies}\DataCollection", "AllowTelemetry", 1, null),
             new ServiceAction("DiagTrack", StartMode.Disabled, StartMode.Automatic),
             new ServiceAction("dmwappushservice", StartMode.Disabled, StartMode.Manual)]),

        new("ad-id-off", TweakCategory.Privacy, Risk.Low, false, WinVer.Both, Restart.None,
            "Рекламный идентификатор",
            "Запрещает приложениям узнавать твой рекламный номер.",
            "Реклама в приложениях не подстраивается под тебя.",
            null,
            [Dword($@"{Hkcu}\AdvertisingInfo", "Enabled", 0, 1)]),

        new("tailored-off", TweakCategory.Privacy, Risk.Low, false, WinVer.Both, Restart.None,
            "Персональные советы по данным диагностики",
            "Windows не использует данные диагностики, чтобы подбирать тебе советы и предложения.",
            "Меньше навязчивых «рекомендаций» в системе.",
            null,
            [Dword($@"{Hkcu}\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, 1)]),

        new("activity-off", TweakCategory.Privacy, Risk.Low, false, WinVer.Both, Restart.None,
            "История действий",
            "Windows перестаёт записывать, какие программы и файлы ты открывал.",
            "Меньше записей на диск и данных о тебе.",
            null,
            [Dword($@"{Policies}\System", "PublishUserActivities", 0, null)]),

        new("suggestions-off", TweakCategory.Privacy, Risk.Low, false, WinVer.Both, Restart.None,
            "Реклама и автоустановка приложений",
            "Выключает рекламу в «Пуске» и на экране блокировки и тихую установку «рекомендованных» приложений.",
            "Сами собой больше не появляются игры и приложения, которые ты не ставил.",
            null,
            [Dword($@"{Hkcu}\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0, 1),
             Dword($@"{Hkcu}\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0, 1),
             Dword($@"{Hkcu}\ContentDeliveryManager", "SubscribedContent-338387Enabled", 0, 1), // the lock screen
             Dword($@"{Hkcu}\ContentDeliveryManager", "SubscribedContent-338388Enabled", 0, 1),
             Dword($@"{Hkcu}\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0, 1)]),

        new("recall-off", TweakCategory.Privacy, Risk.Low, false, WinVer.Win11, Restart.SignOut,
            "Recall (снимки экрана для ИИ)",
            "Запрещает Windows делать снимки экрана каждые несколько секунд для поиска с помощью ИИ.",
            "Ничего не сохраняется о том, что было на экране; меньше нагрузки на диск.",
            null,
            [Dword(@"HKCU\Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, null)]),

        // ── Сеть ──
        new("delivery-p2p-off", TweakCategory.Network, Risk.Low, false, WinVer.Both, Restart.None,
            "Раздача обновлений другим ПК",
            "Windows скачивает обновления только с серверов Microsoft и не раздаёт их чужим компьютерам.",
            "Уменьшает исходящий трафик во время обмена обновлениями.",
            null,
            [Dword($@"{Policies}\DeliveryOptimization", "DODownloadMode", 0, null)]),

        new("delivery-background", TweakCategory.Network, Risk.Medium, false, WinVer.Both, Restart.None,
            "Фоновые загрузки Windows до 20 %",
            "Ограничивает фоновую загрузку через оптимизацию доставки до 20 % доступной скорости интернета.",
            "Оставляет больше полосы игре, когда Windows скачивает обновления.",
            "Обновления и драйверы могут загружаться дольше. Не ограничивает обмен внутри локальной сети. Для Pro и выше, начиная с Windows 10 1803.",
            [Dword($@"{Policies}\DeliveryOptimization", "DOPercentageMaxBackgroundBandwidth", 20, null)]),

        // ── Службы ──
        new("spooler-off", TweakCategory.Services, Risk.Low, false, WinVer.Both, Restart.None,
            "Служба печати",
            "Отключает очередь печати.",
            "Минус постоянно работающая служба и известная лазейка для атак.",
            "Только если принтера нет.",
            [new ServiceAction("Spooler", StartMode.Disabled, StartMode.Automatic)]),

        new("fax-off", TweakCategory.Services, Risk.Low, false, WinVer.Both, Restart.None,
            "Служба факсов",
            "Отключает приём и отправку факсов.",
            "Одной ненужной службой меньше.",
            null,
            [new ServiceAction("Fax", StartMode.Disabled, StartMode.Manual)]),

        new("maps-off", TweakCategory.Services, Risk.Low, false, WinVer.Both, Restart.None,
            "Загрузчик карт",
            "Отключает фоновую загрузку и обновление офлайн-карт для приложения «Карты».",
            "Меньше фоновых загрузок; само приложение «Карты» работает онлайн.",
            null,
            [new ServiceAction("MapsBroker", StartMode.Disabled, StartMode.AutomaticDelayed)]),

        // ── Экспертные ──
        new("sysmain-off", TweakCategory.Services, Risk.High, true, WinVer.Both, Restart.None,
            "SysMain (предзагрузка программ)",
            "Отключает службу, которая заранее грузит в память часто используемые программы.",
            "Меньше фоновой работы диска и занятой памяти — помогает при рывках из-за диска на слабых ПК.",
            "Программы и игры могут запускаться медленнее.",
            [new ServiceAction("SysMain", StartMode.Disabled, StartMode.Automatic)]),

        new("search-index-off", TweakCategory.Services, Risk.High, true, WinVer.Both, Restart.None,
            "Индексирование поиска",
            "Отключает службу, которая постоянно составляет указатель файлов для поиска.",
            "Нет внезапной фоновой нагрузки на диск и процессор после установки игр и обновлений.",
            "Поиск в «Пуске» и Проводнике станет медленным и неполным.",
            [new ServiceAction("WSearch", StartMode.Disabled, StartMode.AutomaticDelayed)]),

        new("hvci-off", TweakCategory.System, Risk.High, true, WinVer.Both, Restart.Reboot,
            "Целостность памяти (защита ядра)",
            "Выключает проверку драйверов в изолированной виртуальной машине.",
            "В части игр +5–10 % FPS, особенно на процессорах до 2020 года.",
            "Защита от вредоносных драйверов выключится; некоторые античиты требуют её включить.",
            // new Windows 11 PCs come with it on, older ones have no value: «По умолчанию» must not switch it on there
            [Dword(@"HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0, 1) with { AbsentIsDefault = true }]),

        new("cpu-mitigations-off", TweakCategory.System, Risk.High, true, WinVer.Both, Restart.Reboot,
            "Защита от уязвимостей процессора",
            "Выключает программные заплатки от уязвимостей Spectre и Meltdown.",
            "Результат зависит от модели процессора и нагрузки. Прирост FPS не гарантирован.",
            "Заметно помогает только процессорам до 2019 года; компьютер станет уязвимее.",
            [Dword(@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "FeatureSettingsOverride", 3, null),
             Dword(@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "FeatureSettingsOverrideMask", 3, null)]),

        new("wu-drivers-off", TweakCategory.System, Risk.Medium, true, WinVer.Both, Restart.None,
            "Драйверы через Windows Update",
            "Windows Update больше не ставит драйверы сам.",
            "Обновление Windows не заменит драйвер видеокарты, который ты выбрал, на старый.",
            "Драйверы исключаются из обычных обновлений Windows. Доступность отдельных обновлений зависит от политики ПК.",
            [Dword($@"{Policies}\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1, null)]),
    ];

    internal static bool SupportsBandwidth(int build, string? edition) =>
        build >= 17134 && edition is not null &&
        new[] { "Professional", "Enterprise", "Education", "IoTEnterprise" }
            .Any(prefix => edition.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    public static IEnumerable<Tweak> Local(int windowsMajor)
    {
        string? edition = null;
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            edition = key?.GetValue("EditionID") as string;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        bool supported = SupportsBandwidth(Environment.OSVersion.Version.Build, edition);
        return For(windowsMajor).Where(t => supported || t.Id != "delivery-background");
    }

    /// <summary>Твики для этой Windows: 10 или 11 (сборка ≥ 22000).</summary>
    public static IEnumerable<Tweak> For(int windowsMajor) =>
        All.Where(t => t.Windows == WinVer.Both || (t.Windows == WinVer.Win11) == (windowsMajor >= 11))
            // Windows 10 never turns memory integrity on by itself: its default is no value at all
            .Select(t => t.Id == "hvci-off" && windowsMajor < 11
                ? t with { Actions = t.Actions.Select(a => a is RegistryAction r ? r with { Default = null } : a).ToList() } : t);
}
