using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Akuma.Core.Telemetry;

namespace Akuma.Core.Games;

/// <summary>
/// Факты об окне переднего плана для <see cref="GameDetector"/>. Дёшево: WinAPI-запросы окна; счётчик GPU по процессу
/// заводится только для кандидата (окно на весь монитор или exe в игровой библиотеке).
/// </summary>
public sealed class WindowsProbe : IDisposable
{
    PdhQuery? _query;
    PdhCounter? _gpu;
    int _gpuPid;

    public WindowFacts? Foreground()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero || GetWindowThreadProcessId(hwnd, out uint pid) == 0 || pid == 0) return null;

        string? path = ImagePath(pid);
        string exe = path is null ? "" : Path.GetFileName(path);
        bool covers = CoversMonitor(hwnd);
        // the GPU counter costs: only for a candidate that is not a browser, player or launcher
        double gpu = !GameDetector.IsExcluded(exe) && (covers || GameDetector.InGameLibrary(path)) ? GpuPct((int)pid) : 0;
        return new WindowFacts((int)pid, exe, path, Title(hwnd), covers, gpu);
    }

    /// <summary>Процесс окна переднего плана (0 — нет окна). Дёшево: два вызова user32.</summary>
    public static int ForegroundPid()
    {
        var hwnd = GetForegroundWindow();
        return hwnd != IntPtr.Zero && GetWindowThreadProcessId(hwnd, out uint pid) != 0 ? (int)pid : 0;
    }

    /// <summary>Имя игры для карточки: название продукта из exe, иначе папка игры в библиотеке, иначе имя exe.</summary>
    public static string Name(string exe, string? path, string title = "")
    {
        if (GameDetector.JavaGame(exe, title) is { } java) return java;
        try
        {
            if (path is not null && FileVersionInfo.GetVersionInfo(path).ProductName is { Length: > 1 } product
                && !product.Contains("Unreal Engine", StringComparison.OrdinalIgnoreCase))
                return GameDetector.DisplayName(product.Trim(), exe);
        }
        catch (FileNotFoundException) { }

        return GameDetector.DisplayName(GameDetector.LibraryFolder(path) ?? Path.GetFileNameWithoutExtension(exe), exe);
    }

    double GpuPct(int pid)
    {
        if (pid != _gpuPid)
        {
            _query?.Dispose();
            (_query, _gpu, _gpuPid) = (null, null, pid);
            try
            {
                _query = new PdhQuery();
                _gpu = _query.Add($@"\GPU Engine(pid_{pid}_*engtype_3D)\Utilization Percentage");
                _query.Collect(); // процентам нужны два замера; значение появится со следующего вызова
            }
            catch (InvalidOperationException) { _gpu = null; } // нет счётчиков GPU в этой системе
            return 0;
        }
        if (_gpu is null) return 0;
        _query!.Collect();
        return Math.Min(100, _gpu.Instances().Sum(i => i.Value));
    }

    /// <summary>Полноэкранное или безрамочное окно: без заголовка и закрывает весь монитор (развёрнутые обычные окна не в счёт).</summary>
    static bool CoversMonitor(IntPtr hwnd)
    {
        const long WS_CAPTION = 0x00C00000;
        if ((GetWindowLongPtrW(hwnd, -16 /* GWL_STYLE */).ToInt64() & WS_CAPTION) == WS_CAPTION) return false;
        if (!GetWindowRect(hwnd, out var r)) return false;
        var mon = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfoW(mon, ref info)) return false;
        var m = info.Monitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    // MainWindowHandle skips owned game windows. Count minimized windows too.
    // A failed enumeration is inconclusive, so do not end a session on that basis.
    // Tool windows and tiny helper windows (tray stubs, splash leftovers) are not the game.
    public static bool HasVisibleWindow(int pid)
    {
        bool completed = EnumWindows(static (hwnd, target) =>
            !IsWindowVisible(hwnd) || GetWindowThreadProcessId(hwnd, out uint owner) == 0 ||
            owner != (uint)target.ToInt32() || !IsGameSized(hwnd), new IntPtr(pid));
        return !completed;
    }

    static bool IsGameSized(IntPtr hwnd)
    {
        if (((long)GetWindowLongPtrW(hwnd, -20 /* GWL_EXSTYLE */) & 0x80 /* WS_EX_TOOLWINDOW */) != 0) return false;
        if (IsIconic(hwnd)) return true; // minimized game: keep recording
        return GetWindowRect(hwnd, out var r) && r.Right - r.Left >= 320 && r.Bottom - r.Top >= 240;
    }

    public static bool IsForeground(int pid) =>
        GetWindowThreadProcessId(GetForegroundWindow(), out uint owner) != 0 && owner == (uint)pid;

    public static string? ImagePath(uint pid)
    {
        var h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
        }
        finally { CloseHandle(h); }
    }

    static string Title(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        return GetWindowTextW(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    public void Dispose() => _query?.Dispose();

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }

    delegate bool EnumWindowCallback(IntPtr hwnd, IntPtr target);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowCallback callback, IntPtr target);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder path, ref int size);
}
