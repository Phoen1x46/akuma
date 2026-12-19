using Microsoft.Win32;

namespace Akuma.Core.Setup;

/// <summary>The program's line in Windows «Приложения»: what is shown there and what «Удалить» runs.</summary>
public interface IUninstallEntry
{
    string? Version();
    void Write(IReadOnlyDictionary<string, object> values);
    void Delete();
}

/// <summary>HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Akuma (needs administrator rights to write).</summary>
public sealed class UninstallEntry : IUninstallEntry
{
    const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Akuma";

    public string? Version()
    {
        using var key = Registry.LocalMachine.OpenSubKey(Key);
        return key?.GetValue("DisplayVersion") as string;
    }

    public void Write(IReadOnlyDictionary<string, object> values)
    {
        using var key = Registry.LocalMachine.CreateSubKey(Key);
        foreach (var (name, value) in values)
            key.SetValue(name, value, value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
    }

    public void Delete() => Registry.LocalMachine.DeleteSubKeyTree(Key, throwOnMissingSubKey: false);
}
