using System.Runtime.InteropServices;

namespace Akuma.Core.Cleaning;

/// <summary>The Recycle Bin of all drives, through the shell — the same as «Очистить корзину» in Explorer.</summary>
public static class RecycleBin
{
    [StructLayout(LayoutKind.Sequential)]
    struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHQueryRecycleBinW(string? rootPath, ref SHQUERYRBINFO info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? rootPath, uint flags);

    const uint NoConfirmation = 0x1, NoProgressUi = 0x2, NoSound = 0x4;
    const int EmptyAlready = unchecked((int)0x8000FFFF); // E_UNEXPECTED: nothing to empty

    public static CleanSize Size()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        int hr = SHQueryRecycleBinW(null, ref info);
        return hr == 0 ? new(info.i64Size, (int)Math.Min(info.i64NumItems, int.MaxValue)) : new(0, 0);
    }

    public static CleanResult Empty()
    {
        var before = Size();
        int hr = SHEmptyRecycleBinW(IntPtr.Zero, null, NoConfirmation | NoProgressUi | NoSound);
        if (hr != 0 && hr != EmptyAlready) Marshal.ThrowExceptionForHR(hr);
        var after = Size();
        return new(Math.Max(0, before.Bytes - after.Bytes), Math.Max(0, before.Files - after.Files), after.Files);
    }
}
