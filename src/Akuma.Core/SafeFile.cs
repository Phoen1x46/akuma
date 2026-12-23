using System.Text;

namespace Akuma.Core;

/// <summary>
/// Replaces a text file so that a power cut or a blue screen leaves either the old text or the new one. A rename alone is not
/// enough: Windows may put the new name on disk before the contents, and the file comes back empty or full of zeros.
/// </summary>
public static class SafeFile
{
    public const string PreviousSuffix = ".bak";

    /// <param name="keepPrevious">the text before this change stays next to it as «.bak» (for files that cannot be made again)</param>
    public static void Write(string path, string text, bool keepPrevious = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            f.Write(Encoding.UTF8.GetBytes(text));
            f.Flush(flushToDisk: true);
        }
        if (keepPrevious && File.Exists(path)) File.Copy(path, path + PreviousSuffix, overwrite: true);
        File.Move(tmp, path, overwrite: true);
    }
}
