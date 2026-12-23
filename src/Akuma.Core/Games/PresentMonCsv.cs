using System.Globalization;

namespace Akuma.Core.Games;

/// <summary>Читает CSV PresentMon 2.x построчно; колонки ищутся по имени, порядок не важен.</summary>
public sealed class PresentMonCsv
{
    bool _appFirst;
    int _columns, _chain = -1, _frame = -1, _cpuBusy = -1, _gpuBusy = -1, _displayed = -1;

    public bool TryHeader(string line)
    {
        var names = line.Split(',');
        int chain = Array.IndexOf(names, "SwapChainAddress"), frame = Array.IndexOf(names, "FrameTime");
        if (chain < 0 || frame < 0) return false;
        (_columns, _chain, _frame) = (names.Length, chain, frame);
        _appFirst = names[0] == "Application";
        _cpuBusy = Array.IndexOf(names, "CPUBusy");
        _gpuBusy = Array.IndexOf(names, "GPUBusy");
        _displayed = Array.IndexOf(names, "DisplayedTime");
        return true;
    }

    public bool TryParse(string line, out string swapChain, out Frame frame)
    {
        swapChain = "";
        frame = default;
        if (_frame < 0 || string.IsNullOrEmpty(line)) return false;
        var v = line.Split(',');
        if (_appFirst && v.Length > _columns) v = v[^_columns..]; // PresentMon does not quote the exe name: a comma in it adds columns
        if (v.Length != _columns || !TryNumber(v[_frame], out double ms)) return false;

        swapChain = v[_chain];
        frame = new Frame(ms, Optional(v, _cpuBusy), Optional(v, _gpuBusy),
            _displayed < 0 || TryNumber(v[_displayed], out _));
        return true;
    }

    /// <summary>Кадры цепочки (swap chain) с наибольшим числом кадров — у игры это её основное окно, а не оверлей или лаунчер.</summary>
    public static IReadOnlyList<Frame> MainChain(IEnumerable<(string SwapChain, Frame Frame)> rows)
    {
        var list = rows as IReadOnlyList<(string SwapChain, Frame Frame)> ?? rows.ToList();
        if (list.Count == 0) return [];
        string main = list.GroupBy(r => r.SwapChain).MaxBy(g => g.Count())!.Key;
        return list.Where(r => r.SwapChain == main).Select(r => r.Frame).ToList();
    }

    static double Optional(string[] v, int i) => i >= 0 && TryNumber(v[i], out double x) ? x : 0;

    static bool TryNumber(string s, out double x) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out x);
}
