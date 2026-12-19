namespace Akuma.Core.Nvidia;

/// <summary>NVDRS_SETTING_TYPE.</summary>
public enum DrsType { Dword, Binary, String, WString, Qword, Float }

/// <summary>NVDRS_SETTING_LOCATION: where the current value comes from.</summary>
public enum DrsLocation { Current, Global, Base, Default }

public sealed record DrsProfileInfo(string Name, bool Predefined, int Apps, int Settings);

/// <summary>
/// One driver setting. <see cref="Value"/>/<see cref="Predefined"/> — only for DWORD settings;
/// <see cref="Text"/> — the value of any other type as text (read only).
/// </summary>
public sealed record DrsSetting(
    uint Id, string Name, DrsType Type, DrsLocation Location, bool CurrentPredefined, uint? Value, uint? Predefined, string? Text);

/// <summary>NVIDIA's driver settings database (DRS): profiles, the programs in them and their settings.</summary>
public interface IDrs : IDisposable
{
    /// <summary>Reads the driver's settings again, dropping what was not saved (someone else may have changed them).</summary>
    void Reload();
    string GlobalProfile();
    IReadOnlyList<DrsProfileInfo> Profiles();
    DrsProfileInfo? Find(string profile);
    /// <summary>The profile the driver uses for this program (exe name), or null.</summary>
    string? FindByExe(string exe);
    IReadOnlyList<string> Apps(string profile);
    /// <summary>Settings set in the profile itself.</summary>
    IReadOnlyList<DrsSetting> Settings(string profile);
    /// <summary>The value the profile gets, its own or inherited (Location says which); null when the driver has none.</summary>
    DrsSetting? Get(string profile, uint id);
    /// <summary>The driver's own default of a DWORD setting (what applies when no profile sets it), or null.</summary>
    uint? DefaultValue(uint id);
    void Set(string profile, uint id, uint value);
    void Delete(string profile, uint id);
    void RestoreDefault(string profile, uint id);
    void CreateProfile(string name, string exe);
    void DeleteProfile(string name);
    void Save();
    void SaveToFile(string path);
    void LoadFromFile(string path);
    IReadOnlyList<(uint Id, string Name)> Available();
}
