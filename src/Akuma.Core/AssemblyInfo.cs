using System.Runtime.InteropServices;

// Akuma runs as administrator: native Windows libraries (pdh, user32, kernel32) are looked for in System32, not in the current
// folder or PATH. A single-file .NET program still tries its own folder first, whatever is written here, so this protects the
// installed copy (only administrators write to Program Files), not one started from Downloads. nvml.dll: see NvmlGpuSource.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
