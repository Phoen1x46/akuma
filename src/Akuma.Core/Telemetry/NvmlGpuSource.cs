using System.Runtime.InteropServices;
using System.Text;

namespace Akuma.Core.Telemetry;

/// <summary>
/// NVIDIA GPUs through NVML, the library that ships with every NVIDIA driver (nvidia-smi uses it).
/// Read-only: Akuma never changes clocks or power limits.
/// </summary>
public sealed class NvmlGpuSource : IGpuSource
{
    public static IGpuSource? ForAdapter(string? name) =>
        name is null or SystemInfo.SystemInfoReader.NoData || name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
            ? new NvmlGpuSource() : null;

    private const string Lib = "nvml.dll";
    private IntPtr _device;
    private bool _initialized;
    private long _retryAt; // Environment.TickCount64

    static NvmlGpuSource()
    {
        // load only the driver's copy (System32 or the legacy NVSMI folder), never a nvml.dll lying next to Akuma.exe
        NativeLibrary.SetDllImportResolver(typeof(NvmlGpuSource).Assembly, (name, _, _) =>
        {
            if (name != Lib) return IntPtr.Zero;
            string[] candidates =
            [
                Path.Combine(Environment.SystemDirectory, Lib),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVSMI", Lib),
            ];
            foreach (var path in candidates)
                if (NativeLibrary.TryLoad(path, out var handle)) return handle;
            throw new DllNotFoundException(Lib);
        });
    }

    public GpuSnapshot? Read()
    {
        if (!EnsureDevice()) return null;

        var name = new byte[96];
        var gpuName = nvmlDeviceGetName(_device, name, (uint)name.Length) == 0
            ? Encoding.ASCII.GetString(name).TrimEnd('\0')
            : "NVIDIA";

        double? load = nvmlDeviceGetUtilizationRates(_device, out var util) == 0 ? util.Gpu : null;
        double? temp = nvmlDeviceGetTemperature(_device, 0, out var t) == 0 ? t : null;
        double? clock = nvmlDeviceGetClockInfo(_device, 0, out var mhz) == 0 ? mhz : null;
        double? power = nvmlDeviceGetPowerUsage(_device, out var mw) == 0 ? Math.Round(mw / 1000.0, 1) : null;
        double? vramUsed = null, vramTotal = null;
        if (nvmlDeviceGetMemoryInfo(_device, out var mem) == 0)
        {
            vramUsed = Math.Round(mem.Used / (double)(1L << 30), 2);
            vramTotal = Math.Round(mem.Total / (double)(1L << 30), 1);
        }
        var reasons = nvmlDeviceGetCurrentClocksThrottleReasons(_device, out var mask) == 0 ? ThrottleReasons.Decode(mask) : null;
        double? fan = nvmlDeviceGetFanSpeed(_device, out var fanPct) == 0 ? fanPct : null; // laptops have no fan reading

        if (load is null && temp is null && clock is null && power is null && vramTotal is null && fan is null)
        {
            // the driver was reset or updated: the old handle and the old session are both useless
            (_device, _initialized) = (IntPtr.Zero, false);
            return null;
        }
        return new GpuSnapshot(gpuName, load, temp, clock, power, vramUsed, vramTotal, reasons, fan);
    }

    private bool EnsureDevice()
    {
        if (_device != IntPtr.Zero) return true;
        if (Environment.TickCount64 < _retryAt) return false;
        try
        {
            if (!_initialized) _initialized = nvmlInit_v2() == 0;
            if (_initialized && nvmlDeviceGetHandleByIndex_v2(0, out _device) == 0) return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        _retryAt = Environment.TickCount64 + 30_000; // a driver being installed comes back, and Akuma sits in the tray for days
        (_device, _initialized) = (IntPtr.Zero, false); // meanwhile the Windows counters take over
        return false;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Utilization { public uint Gpu, Memory; }
    [StructLayout(LayoutKind.Sequential)] private struct Memory { public ulong Total, Free, Used; }

    [DllImport(Lib)] private static extern int nvmlInit_v2();
    [DllImport(Lib)] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport(Lib)] private static extern int nvmlDeviceGetName(IntPtr device, byte[] name, uint length);
    [DllImport(Lib)] private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Utilization util);
    [DllImport(Lib)] private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint celsius);
    [DllImport(Lib)] private static extern int nvmlDeviceGetClockInfo(IntPtr device, int clockType, out uint mhz);
    [DllImport(Lib)] private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
    [DllImport(Lib)] private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out Memory memory);
    [DllImport(Lib)] private static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr device, out ulong reasons);
    [DllImport(Lib)] private static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint percent);
}
