using System.Runtime.InteropServices;
using System.Text;

namespace Akuma.Core.Nvidia;

/// <summary>A DRS session of the NVIDIA driver. Changes stay in the session until <see cref="Save"/>. All calls are serialized.</summary>
public sealed class NvDrs : IDrs
{
    readonly object _lock = new();
    IntPtr _session;

    NvDrs(IntPtr session) => _session = session;

    /// <summary>Opens a session with the driver's current settings; «Видеокарта NVIDIA не найдена» without NVIDIA.</summary>
    public static NvDrs Open()
    {
        NvApi.Check(NvApi.Initialize(), "Initialize");
        NvApi.Check(NvApi.CreateSession(out var s), "CreateSession");
        try { NvApi.Check(NvApi.LoadSettings(s), "LoadSettings"); }
        catch { NvApi.DestroySession(s); throw; }
        return new NvDrs(s);
    }

    T Locked<T>(Func<T> work) { lock (_lock) { ObjectDisposedException.ThrowIf(_session == IntPtr.Zero, this); return work(); } }
    void Locked(Action work) => Locked(() => { work(); return 0; });

    public void Reload() => Locked(() => NvApi.Check(NvApi.LoadSettings(_session), "LoadSettings"));

    static NvApi.Text Text(string s) => new() { Value = s };

    IntPtr Handle(string profile)
    {
        var name = Text(profile);
        NvApi.Check(NvApi.FindProfileByName(_session, ref name, out var h), "FindProfileByName");
        return h;
    }

    NvApi.Profile Info(IntPtr h)
    {
        var p = NvApi.NewProfile();
        NvApi.Check(NvApi.GetProfileInfo(_session, h, ref p), "GetProfileInfo");
        return p;
    }

    static DrsProfileInfo View(NvApi.Profile p) => new(p.Name, p.IsPredefined != 0, (int)p.NumOfApps, (int)p.NumOfSettings);

    public string GlobalProfile() => Locked(() =>
    {
        NvApi.Check(NvApi.GetCurrentGlobalProfile(_session, out var h), "GetCurrentGlobalProfile");
        return Info(h).Name;
    });

    public IReadOnlyList<DrsProfileInfo> Profiles() => Locked(() =>
    {
        var list = new List<DrsProfileInfo>();
        for (uint i = 0; ; i++)
        {
            int status = NvApi.EnumProfiles(_session, i, out var h);
            if (status == NvApi.EndEnumeration) break;
            NvApi.Check(status, "EnumProfiles");
            list.Add(View(Info(h)));
        }
        return (IReadOnlyList<DrsProfileInfo>)list;
    });

    public DrsProfileInfo? Find(string profile) => Locked(() =>
    {
        var name = Text(profile);
        int status = NvApi.FindProfileByName(_session, ref name, out var h);
        if (status == NvApi.ProfileNotFound) return null;
        NvApi.Check(status, "FindProfileByName");
        return View(Info(h));
    });

    public string? FindByExe(string exe) => Locked(() =>
    {
        var name = Text(exe);
        var app = NvApi.NewApp();
        int status = NvApi.FindApplicationByName(_session, ref name, out var h, ref app);
        if (status is NvApi.ExecutableNotFound or NvApi.ProfileNotFound) return null;
        NvApi.Check(status, "FindApplicationByName");
        return Info(h).Name;
    });

    public IReadOnlyList<string> Apps(string profile) => Locked(() =>
    {
        var h = Handle(profile);
        return (IReadOnlyList<string>)Batch<NvApi.App>((int)Info(h).NumOfApps, () => NvApi.NewApp(),
            (uint n, IntPtr buf, out uint count) => { count = n; return NvApi.EnumApplications(_session, h, 0, ref count, buf); }, "EnumApplications")
            .Select(a => a.AppName).ToList();
    });

    public IReadOnlyList<DrsSetting> Settings(string profile) => Locked(() =>
    {
        var h = Handle(profile);
        return (IReadOnlyList<DrsSetting>)Batch<NvApi.Setting>((int)Info(h).NumOfSettings, NvApi.NewSetting,
            (uint n, IntPtr buf, out uint count) => { count = n; return NvApi.EnumSettings(_session, h, 0, ref count, buf); }, "EnumSettings")
            .Select(Read).ToList();
    });

    delegate int Enum(uint capacity, IntPtr buffer, out uint count);

    /// <summary>All items of a profile in one call (as the driver expects): a buffer of <paramref name="capacity"/> versioned structs.</summary>
    static List<T> Batch<T>(int capacity, Func<T> fresh, Enum call, string function) where T : struct
    {
        var list = new List<T>();
        if (capacity <= 0) return list;
        int size = Marshal.SizeOf<T>();
        var buf = Marshal.AllocHGlobal(size * capacity);
        try
        {
            for (int i = 0; i < capacity; i++) Marshal.StructureToPtr(fresh(), buf + i * size, false);
            int status = call((uint)capacity, buf, out uint count);
            if (status == NvApi.EndEnumeration) return list;
            NvApi.Check(status, function);
            for (int i = 0; i < Math.Min(count, (uint)capacity); i++) list.Add(Marshal.PtrToStructure<T>(buf + i * size));
        }
        finally { Marshal.FreeHGlobal(buf); }
        return list;
    }

    public DrsSetting? Get(string profile, uint id) => Locked(() =>
    {
        var h = Handle(profile);
        var s = NvApi.NewSetting();
        int status = NvApi.GetSetting(_session, h, id, ref s);
        if (status == NvApi.SettingNotFound) return null;
        NvApi.Check(status, "GetSetting");
        return Read(s);
    });

    readonly Dictionary<uint, uint?> _defaults = [];

    public uint? DefaultValue(uint id) => Locked(() => _defaults.TryGetValue(id, out var known) ? known : _defaults[id] = AskDefault(id));

    static uint? AskDefault(uint id)
    {
        var buf = Marshal.AllocHGlobal(NvApi.SettingValuesSize);
        try
        {
            Marshal.WriteInt32(buf, 0, unchecked((int)NvApi.SettingValuesVersion));
            uint max = 100;
            if (NvApi.EnumAvailableSettingValues(id, ref max, buf) != NvApi.Ok) return null;
            return Marshal.ReadInt32(buf, 8) == (int)DrsType.Dword ? (uint?)unchecked((uint)Marshal.ReadInt32(buf, 12)) : null;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    public void Set(string profile, uint id, uint value) => Locked(() =>
    {
        var h = Handle(profile);
        var s = NvApi.NewSetting();
        s.Id = id;
        s.Type = (uint)DrsType.Dword;
        BitConverter.TryWriteBytes(s.Current, value);
        NvApi.Check(NvApi.SetSetting(_session, h, ref s), "SetSetting");
    });

    public void Delete(string profile, uint id) => Locked(() =>
    {
        int status = NvApi.DeleteProfileSetting(_session, Handle(profile), id);
        if (status != NvApi.SettingNotFound) NvApi.Check(status, "DeleteProfileSetting");
    });

    public void RestoreDefault(string profile, uint id) => Locked(() =>
    {
        int status = NvApi.RestoreProfileDefaultSetting(_session, Handle(profile), id);
        if (status != NvApi.SettingNotFound) NvApi.Check(status, "RestoreProfileDefaultSetting");
    });

    public void CreateProfile(string name, string exe) => Locked(() =>
    {
        var info = NvApi.NewProfile(name);
        NvApi.Check(NvApi.CreateProfile(_session, ref info, out var h), "CreateProfile");
        var app = NvApi.NewApp(exe);
        app.FriendlyName = name;
        int status = NvApi.CreateApplication(_session, h, ref app);
        if (status != NvApi.Ok)
        {
            NvApi.DeleteProfile(_session, h); // no half-made profile without its program
            NvApi.Check(status, "CreateApplication");
        }
    });

    public void DeleteProfile(string name) => Locked(() => NvApi.Check(NvApi.DeleteProfile(_session, Handle(name)), "DeleteProfile"));

    public void Save() => Locked(() => NvApi.Check(NvApi.SaveSettings(_session), "SaveSettings"));

    public void SaveToFile(string path) => Locked(() =>
    {
        var file = Text(Path.GetFullPath(path));
        NvApi.Check(NvApi.SaveSettingsToFile(_session, ref file), "SaveSettingsToFile");
    });

    public void LoadFromFile(string path) => Locked(() =>
    {
        var file = Text(Path.GetFullPath(path));
        NvApi.Check(NvApi.LoadSettingsFromFile(_session, ref file), "LoadSettingsFromFile");
    });

    public IReadOnlyList<(uint Id, string Name)> Available() => Locked(() =>
    {
        var ids = new uint[8192];
        uint count = (uint)ids.Length;
        NvApi.Check(NvApi.EnumAvailableSettingIds(ids, ref count), "EnumAvailableSettingIds");
        var list = new List<(uint, string)>();
        foreach (var id in ids.Take((int)count)) list.Add((id, NameOf(id, null)));
        return (IReadOnlyList<(uint Id, string Name)>)list;
    });

    readonly Dictionary<uint, string> _names = [];

    /// <summary>The driver leaves the name empty when it lists settings: it is asked once per id.</summary>
    string NameOf(uint id, string? given)
    {
        if (!string.IsNullOrEmpty(given)) return given;
        if (_names.TryGetValue(id, out var known)) return known;
        var name = Text("");
        return _names[id] = NvApi.GetSettingNameFromId(id, ref name) == NvApi.Ok ? name.Value ?? "" : "";
    }

    DrsSetting Read(NvApi.Setting s)
    {
        var type = (DrsType)s.Type;
        bool hasPredefined = s.IsPredefinedValid != 0;
        return new(s.Id, NameOf(s.Id, s.Name), type, (DrsLocation)s.Location, s.IsCurrentPredefined != 0,
            type == DrsType.Dword ? BitConverter.ToUInt32(s.Current, 0) : null,
            type == DrsType.Dword && hasPredefined ? BitConverter.ToUInt32(s.Predefined, 0) : null,
            type == DrsType.Dword ? null : TextOf(type, s.Current));
    }

    /// <summary>A non-DWORD value as text, for showing only.</summary>
    static string TextOf(DrsType type, byte[] v) => type switch
    {
        DrsType.String or DrsType.WString => Encoding.Unicode.GetString(v, 0, 4096).Split('\0')[0],
        DrsType.Qword => $"0x{BitConverter.ToUInt64(v, 0):X16}",
        DrsType.Float => BitConverter.ToSingle(v, 0).ToString(System.Globalization.CultureInfo.InvariantCulture),
        DrsType.Binary => $"{BitConverter.ToUInt32(v, 0)} байт",
        _ => "",
    };

    public void Dispose()
    {
        lock (_lock)
        {
            if (_session == IntPtr.Zero) return;
            NvApi.DestroySession(_session);
            _session = IntPtr.Zero;
        }
    }
}
