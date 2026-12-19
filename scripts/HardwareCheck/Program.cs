using System.Text;
using Akuma.Core.SystemInfo;
using Akuma.Core.Telemetry;

Console.OutputEncoding = Encoding.UTF8;
var info = SystemInfoReader.Read();
Console.WriteLine($"Akuma {info.Version} | {info.Os} | {info.Cpu} | {info.Gpu}");
Console.WriteLine("Проверяю доступ к датчикам. Примерно 5 секунд…");
using var cpu = Try(() => new SystemSource());
using var counters = Try(() => new PdhGpuSource(info.Gpu));
var nvml = Try(() => NvmlGpuSource.ForAdapter(info.Gpu));
var telemetry = new TelemetryService(cpu, nvml, counters);
var history = new List<TelemetrySnapshot>();
bool windowsGpu = false;
for (int i = 0; i < 5; i++)
{
    Thread.Sleep(1000);
    history.Add(telemetry.Sample());
    if (Try(() => counters?.Read())?.LoadPct is >= 0 and <= 100) windowsGpu = true;
}
bool cpuRead = history.Any(s => s.CpuLoadPct is >= 0 and <= 100);
bool ramRead = history.Any(s => s.RamTotalGb > 0 && s.RamUsedGb >= 0 && s.RamUsedGb <= s.RamTotalGb);
bool gpuRead = history.Any(s => s.Gpu?.LoadPct is >= 0 and <= 100);
Report("Нагрузка процессора", cpuRead);
Report("Частота процессора", history.Any(s => s.CpuClockMhz > 0));
Report("Оперативная память", ramRead);
Report("Активность диска", history.Any(s => s.DiskActivePct is >= 0 and <= 100));
Report("Нагрузка GPU в Akuma", gpuRead);
Report("Счётчики GPU Windows", windowsGpu);
Report("Выделенная видеопамять", history.Any(s => s.Gpu?.VramUsedGb >= 0));
Report("Температура GPU", history.Any(s => s.Gpu?.TempC is > 0 and < 150));
Console.WriteLine("На Radeon и Intel температура может быть недоступна. Это не мешает записи FPS.");
Console.WriteLine("Проверка показывает доступность показаний, точность не оценивается.");
if (!Console.IsInputRedirected && !Console.IsOutputRedirected && !args.Contains("--quiet"))
{
    Console.WriteLine("Нажми Enter, чтобы закрыть.");
    Console.ReadLine();
}
return cpuRead && ramRead && gpuRead ? 0 : 1;

static T? Try<T>(Func<T?> read) where T : class
{
    try { return read(); }
    catch (Exception) { return null; }
}

static void Report(string name, bool ok) => Console.WriteLine($"{name} — {(ok ? "есть данные" : "нет данных")}");
