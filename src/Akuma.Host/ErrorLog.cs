namespace Akuma.Host;

/// <summary>Unexpected errors go to error.log in Akuma's data folder and, on the UI thread, to a short Russian message.</summary>
internal static class ErrorLog
{
    private const long MaxBytes = 512 * 1024;

    public static readonly string Path = System.IO.Path.Combine(DataFolder.Root, "error.log");

    public static void Write(Exception? ex)
    {
        if (ex is null) return;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            if (File.Exists(Path) && new FileInfo(Path).Length > MaxBytes) File.Delete(Path);
            File.AppendAllText(Path, $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {ex}\n\n");
        }
        catch { /* logging must never crash Akuma */ }
    }

    public static void Report(Exception ex)
    {
        Write(ex);
        MessageBox.Show($"Что-то пошло не так, но Akuma продолжит работу.\n\nПодробности записаны в файл:\n{Path}",
            "Akuma", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
