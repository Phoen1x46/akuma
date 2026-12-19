namespace Akuma.Core.Nvidia;

/// <summary>Match: the ids that tell this choice is on (default: all it writes).</summary>
public sealed record NvChoice(string Label, (uint Id, uint Value)[] Writes, uint[]? Match = null);

public sealed record NvItem(string Key, string Group, string Title, string What, uint[] Ids, NvChoice[] Choices, bool GlobalOnly = false);

/// <summary>
/// The «Понятный» mode: the settings that matter, in plain words. Ids and values are from NVIDIA's NvApiDriverSettings.h.
/// </summary>
public static class NvidiaCatalog
{
    const uint Frl = 0x10835002, PreRender = 0x007BA09E, PState = 0x1057EB71, VSync = 0x00A879CF, TearControl = 0x005A375C,
        VrrApp = 0x10A879CF, VrrMode = 0x1194F158, Refresh = 0x0064B541, TexQuality = 0x00CE2691, AnisoMode = 0x10D2BB16,
        AnisoLevel = 0x101E61A9, NoNegLod = 0x0019BB68, TrilinSlope = 0x002ECAF2, AnisoOpts = 0x00E73211, Upscaling = 0x10444444,
        Fxaa = 0x1074C972, Mfaa = 0x0098C1AC, Ao = 0x00667329, Threads = 0x20C1221E, Triple = 0x20FDD1F9, ShaderCache = 0x00AC8497;

    static NvChoice C(string label, uint id, uint value) => new(label, [(id, value)]);
    static NvChoice[] OffOn(uint id) => [C("Выкл", id, 0), C("Вкл", id, 1)];

    public static readonly IReadOnlyList<NvItem> Items =
    [
        new("frl", "Задержка и кадры", "Ограничение кадров",
            "Не даёт видеокарте рисовать больше кадров, чем нужно: меньше нагрев и шум, ровнее время кадра. С G-SYNC ставь на 3 ниже частоты монитора (141 при 144 Гц).",
            [Frl], [C("Выкл", Frl, 0), C("60", Frl, 60), C("120", Frl, 120), C("141", Frl, 141), C("144", Frl, 144), C("165", Frl, 165), C("237", Frl, 237), C("240", Frl, 240)]),
        new("latency", "Задержка и кадры", "Режим низкой задержки",
            "Сколько кадров процессор готовит заранее. «1 кадр» уменьшает задержку ввода, когда упор в видеокарту. В играх с NVIDIA Reflex не нужен — Reflex делает это лучше.",
            [PreRender], [C("Решает игра", PreRender, 0), C("1 кадр", PreRender, 1), C("2 кадра", PreRender, 2), C("3 кадра", PreRender, 3)]),

        new("vsync", "Синхронизация", "Вертикальная синхронизация",
            "Убирает разрывы картинки ценой задержки. С G-SYNC обычно «Вкл» здесь и «Выкл» в самой игре. «Быстрая» — без лишней задержки, когда FPS намного выше частоты монитора.",
            [VSync], [C("Решает игра", VSync, 0x60925292), C("Выкл", VSync, 0x08416747), C("Вкл", VSync, 0x47814940), C("Быстрая", VSync, 0x18888888), C("Половина частоты", VSync, 0x32610244)]),
        new("adaptive", "Синхронизация", "Адаптивная синхронизация",
            "Включает V-Sync только пока FPS выше частоты монитора, а при просадках отключает его, чтобы не было рывков.",
            [TearControl], [C("Выкл", TearControl, 0x96861077), C("Вкл", TearControl, 0x99941284)]),
        new("vrrapp", "Синхронизация", "G-SYNC в этой игре",
            "Разрешает переменную частоту обновления монитора в игре или заставляет его работать с постоянной частотой.",
            [VrrApp], [C("G-SYNC", VrrApp, 0), C("Постоянная частота", VrrApp, 4), C("Выкл", VrrApp, 1)]),
        new("vrrmode", "Синхронизация", "Режим G-SYNC",
            "Где работает G-SYNC: только в полноэкранных играх или ещё и в играх в окне.",
            [VrrMode], [C("Выкл", VrrMode, 0), C("Только полный экран", VrrMode, 1), C("Полный экран и окно", VrrMode, 2)], GlobalOnly: true),
        new("refresh", "Синхронизация", "Предпочтительная частота обновления",
            "«Наивысшая» заставляет игры, которые сами выбирают 60 Гц, работать на максимальной частоте монитора.",
            [Refresh], [C("Решает игра", Refresh, 0), C("Наивысшая", Refresh, 1)]),

        new("texquality", "Качество картинки", "Качество фильтрации текстур",
            "На современных видеокартах почти не влияет на FPS. «Высокое качество» убирает мерцание текстур.",
            [TexQuality], [C("Высокое качество", TexQuality, 0xFFFFFFF6), C("Качество", TexQuality, 0), C("Производительность", TexQuality, 0x0A), C("Высокая производительность", TexQuality, 0x14)]),
        new("aniso", "Качество картинки", "Анизотропная фильтрация",
            "Чёткость текстур под углом — дорог, полов, стен. 16× на современных видеокартах почти бесплатна.",
            [AnisoMode, AnisoLevel], // «Решает игра» matches on the mode alone: the level means nothing then
            [new("Решает игра", [(AnisoMode, 0), (AnisoLevel, 1)], [AnisoMode]), new("2×", [(AnisoMode, 1), (AnisoLevel, 2)]), new("4×", [(AnisoMode, 1), (AnisoLevel, 4)]),
             new("8×", [(AnisoMode, 1), (AnisoLevel, 8)]), new("16×", [(AnisoMode, 1), (AnisoLevel, 16)])]),
        new("neglod", "Качество картинки", "Отрицательный уровень детализации",
            "«Привязка» убирает мерцание и «песок» на текстурах, если игра делает их слишком резкими.",
            [NoNegLod], [C("Разрешить", NoNegLod, 0), C("Привязка", NoNegLod, 1)]),
        new("trilinear", "Качество картинки", "Трилинейная оптимизация",
            "Экономит немного производительности ценой лёгкой размытости на границах уровней детализации текстур.",
            [TrilinSlope], [C("Вкл", TrilinSlope, 0), C("Выкл", TrilinSlope, 1)]),
        new("anisoopt", "Качество картинки", "Оптимизация анизотропной выборки",
            "Упрощает анизотропную фильтрацию ради крошечного прироста FPS; может давать мерцание текстур.",
            [AnisoOpts], OffOn(AnisoOpts)),
        new("upscaling", "Качество картинки", "Масштабирование NVIDIA",
            "Позволяет играть в меньшем разрешении: драйвер растянет картинку до разрешения экрана и добавит резкости.",
            [Upscaling], OffOn(Upscaling)),
        new("fxaa", "Качество картинки", "FXAA",
            "Дешёвое сглаживание поверх всей картинки, включая интерфейс, — размывает мелкий текст. Сглаживание самой игры обычно лучше.",
            [Fxaa], OffOn(Fxaa)),
        new("mfaa", "Качество картинки", "MFAA",
            "Ускоряет сглаживание MSAA в играх на DirectX 10–11. Если MSAA в игре выключено, ничего не делает.",
            [Mfaa], OffOn(Mfaa)),
        new("ao", "Качество картинки", "Фоновое затенение",
            "Добавляет мягкие тени в углах в старых играх, где этого нет. Заметно снижает FPS.",
            [Ao], [C("Выкл", Ao, 0), C("Производительность", Ao, 1), C("Качество", Ao, 2), C("Высокое качество", Ao, 3)]),

        new("power", "Питание и кэш", "Режим управления питанием",
            "«Максимальная производительность» держит частоты высокими и убирает провалы при смене нагрузки, но греет карту и на рабочем столе. Лучше ставить в профиль игры, а не в глобальный.",
            [PState], [C("Оптимальное энергопотребление", PState, 5), C("Адаптивный", PState, 0), C("Максимальная производительность", PState, 1), C("Постоянная производительность", PState, 3)]),
        new("shadercache", "Питание и кэш", "Размер кэша шейдеров",
            "Сколько места на диске хранить для готовых шейдеров игр. Больше кэш — реже подтормаживания при первом запуске уровней.",
            [ShaderCache], [C("5 ГБ", ShaderCache, 0x1400), C("10 ГБ", ShaderCache, 0x2800), C("16 ГБ", ShaderCache, 0x4000), C("100 ГБ", ShaderCache, 0x19000), C("Без ограничения", ShaderCache, 0xFFFFFFFF)]),
        new("threads", "Питание и кэш", "Потоковая оптимизация",
            "Переносит часть работы драйвера на другие ядра процессора. Обычно помогает; в редких старых играх вызывает рывки.",
            [Threads], [C("Авто", Threads, 0), C("Вкл", Threads, 1), C("Выкл", Threads, 2)]),
        new("triple", "Питание и кэш", "Тройная буферизация (OpenGL)",
            "Сглаживает FPS при включённой V-Sync, но только в играх на OpenGL. В DirectX и Vulkan не работает.",
            [Triple], OffOn(Triple)),
    ];

    /// <summary>The Russian title of a setting id, when the catalog knows it.</summary>
    public static string? TitleOf(uint id) => Items.FirstOrDefault(i => i.Ids.Contains(id))?.Title;
}
