using System.Runtime.InteropServices;

namespace Akuma.Core.Nvidia;

public sealed class NvApiException(int status, string function) : Exception(NvApi.Say(status))
{
    public int Status { get; } = status;
    public string Function { get; } = function;
}

/// <summary>
/// NVAPI from the NVIDIA driver (nvapi64.dll): functions are looked up by id through nvapi_QueryInterface.
/// Ids, structures and status codes are from the NVAPI SDK (github.com/NVIDIA/nvapi: nvapi_interface.h, nvapi.h, nvapi_lite_common.h).
/// </summary>
internal static class NvApi
{
    public const int Ok = 0, LibraryNotFound = -2, NoImplementation = -3, DeviceNotFound = -6, EndEnumeration = -7,
        InvalidUserPrivilege = -137, SettingNotFound = -160, ProfileNotFound = -163, ProfileNameInUse = -164,
        ExecutableNotFound = -166, ExecutableInUse = -167;

    public static string Say(int status) => status switch
    {
        InvalidUserPrivilege => "Нужны права администратора",
        DeviceNotFound or LibraryNotFound => "Видеокарта NVIDIA не найдена",
        ProfileNotFound => "Профиль не найден",
        ProfileNameInUse => "Профиль с таким именем уже есть",
        ExecutableInUse => "Эта программа уже есть в другом профиле",
        _ => $"Драйвер NVIDIA ответил ошибкой (код {status})",
    };

    // ── structures (pack 4, NvAPI_UnicodeString = 2048 UTF-16 units, unions = 4100 bytes) ──

    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
    public struct Text
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)] public string Value;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
    public struct Profile
    {
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)] public string Name;
        public uint GpuSupport, IsPredefined, NumOfApps, NumOfSettings;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
    public struct App
    {
        public uint Version, IsPredefined;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)] public string AppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)] public string FriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)] public string Launcher;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)] public string FileInFolder;
        public uint Flags; // isMetro:1, isCommandLine:1
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)] public string CommandLine;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
    public struct Setting
    {
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)] public string Name;
        public uint Id, Type, Location, IsCurrentPredefined, IsPredefinedValid;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4100)] public byte[] Predefined;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4100)] public byte[] Current;
    }

    public static readonly uint ProfileVersion = (uint)Marshal.SizeOf<Profile>() | (1u << 16);
    public static readonly uint SettingVersion = (uint)Marshal.SizeOf<Setting>() | (1u << 16);
    public static readonly uint AppVersion = (uint)Marshal.SizeOf<App>() | (4u << 16);

    /// <summary>NVDRS_SETTING_VALUES: version, count, type, default (4100-byte union), 100 values — read as raw bytes.</summary>
    public const int SettingValuesSize = 12 + 4100 + 100 * 4100;
    public const uint SettingValuesVersion = SettingValuesSize | (1u << 16);

    public static Profile NewProfile(string name = "") => new() { Version = ProfileVersion, Name = name };
    public static App NewApp(string name = "") => new() { Version = AppVersion, AppName = name, FriendlyName = "", Launcher = "", FileInFolder = "", CommandLine = "" };
    public static Setting NewSetting() => new() { Version = SettingVersion, Name = "", Predefined = new byte[4100], Current = new byte[4100] };

    // ── functions ──

    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr QueryInterface(uint id);

    static T Fn<T>(uint id) where T : Delegate
    {
        IntPtr p;
        try { p = QueryInterface(id); }
        catch (DllNotFoundException) { throw new NvApiException(LibraryNotFound, typeof(T).Name); }
        catch (EntryPointNotFoundException) { throw new NvApiException(LibraryNotFound, typeof(T).Name); }
        if (p == IntPtr.Zero) throw new NvApiException(NoImplementation, typeof(T).Name);
        return Marshal.GetDelegateForFunctionPointer<T>(p);
    }

    public static void Check(int status, string function)
    {
        if (status != Ok) throw new NvApiException(status, function);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int InitializeFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int CreateSessionFn(out IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int SessionFn(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int FileFn(IntPtr session, ref Text file);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int CreateProfileFn(IntPtr session, ref Profile info, out IntPtr profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int ProfileFn(IntPtr session, IntPtr profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int GetProfileFn(IntPtr session, out IntPtr profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int ProfileInfoFn(IntPtr session, IntPtr profile, ref Profile info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int FindProfileFn(IntPtr session, ref Text name, out IntPtr profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int EnumProfilesFn(IntPtr session, uint index, out IntPtr profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int CreateAppFn(IntPtr session, IntPtr profile, ref App app);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int EnumAppsFn(IntPtr session, IntPtr profile, uint start, ref uint count, IntPtr apps);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int FindAppFn(IntPtr session, ref Text exe, out IntPtr profile, ref App app);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int SetSettingFn(IntPtr session, IntPtr profile, ref Setting setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int GetSettingFn(IntPtr session, IntPtr profile, uint id, ref Setting setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int EnumSettingsFn(IntPtr session, IntPtr profile, uint start, ref uint count, IntPtr settings);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int SettingIdFn(IntPtr session, IntPtr profile, uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int AvailableIdsFn([Out] uint[] ids, ref uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int SettingNameFn(uint id, ref Text name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int SettingValuesFn(uint id, ref uint max, IntPtr values);

    public static InitializeFn Initialize => Fn<InitializeFn>(0x0150E828); // not cached: a driver installed later is picked up
    public static CreateSessionFn CreateSession => Fn<CreateSessionFn>(0x0694D52E);
    public static SessionFn DestroySession => Fn<SessionFn>(0xDAD9CFF8);
    public static SessionFn LoadSettings => Fn<SessionFn>(0x375DBD6B);
    public static SessionFn SaveSettings => Fn<SessionFn>(0xFCBC7E14);
    public static FileFn LoadSettingsFromFile => Fn<FileFn>(0xD3EDE889);
    public static FileFn SaveSettingsToFile => Fn<FileFn>(0x2BE25DF8);
    public static CreateProfileFn CreateProfile => Fn<CreateProfileFn>(0xCC176068);
    public static ProfileFn DeleteProfile => Fn<ProfileFn>(0x17093206);
    public static GetProfileFn GetCurrentGlobalProfile => Fn<GetProfileFn>(0x617BFF9F);
    public static ProfileInfoFn GetProfileInfo => Fn<ProfileInfoFn>(0x61CD6FD6);
    public static FindProfileFn FindProfileByName => Fn<FindProfileFn>(0x7E4A9A0B);
    public static EnumProfilesFn EnumProfiles => Fn<EnumProfilesFn>(0xBC371EE0);
    public static CreateAppFn CreateApplication => Fn<CreateAppFn>(0x4347A9DE);
    public static EnumAppsFn EnumApplications => Fn<EnumAppsFn>(0x7FA2173A);
    public static FindAppFn FindApplicationByName => Fn<FindAppFn>(0xEEE566B2);
    public static SetSettingFn SetSetting => Fn<SetSettingFn>(0x577DD202);
    public static GetSettingFn GetSetting => Fn<GetSettingFn>(0x73BF8338);
    public static EnumSettingsFn EnumSettings => Fn<EnumSettingsFn>(0xAE3039DA);
    public static AvailableIdsFn EnumAvailableSettingIds => Fn<AvailableIdsFn>(0xF020614A);
    public static SettingNameFn GetSettingNameFromId => Fn<SettingNameFn>(0xD61CBE6E);
    public static SettingValuesFn EnumAvailableSettingValues => Fn<SettingValuesFn>(0x2EC39F90);
    public static SettingIdFn DeleteProfileSetting => Fn<SettingIdFn>(0xE4A26362);
    public static SettingIdFn RestoreProfileDefaultSetting => Fn<SettingIdFn>(0x53F0381E);
}
