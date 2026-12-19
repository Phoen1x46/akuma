using System.Runtime.InteropServices;

// Akuma runs as administrator: native Windows libraries (pdh, user32, kernel32) are loaded from System32 only,
// never from the folder Akuma.exe was started in (e.g. Downloads). nvml.dll has its own resolver in NvmlGpuSource.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
