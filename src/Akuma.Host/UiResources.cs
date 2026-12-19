using System.Reflection;

namespace Akuma.Host;

/// <summary>Serves the embedded UI (ui/dist) by normalized resource name.</summary>
internal static class UiResources
{
    private static readonly Assembly Asm = typeof(UiResources).Assembly;

    // RecursiveDir produces backslashes on Windows: map "ui/assets/x.js" -> actual manifest name
    private static readonly Dictionary<string, string> Names = Asm.GetManifestResourceNames()
        .ToDictionary(n => n.Replace('\\', '/'), n => n, StringComparer.OrdinalIgnoreCase);

    public static bool HasUi => Names.ContainsKey("ui/index.html");

    public static Stream? Open(string resource) =>
        Names.TryGetValue(resource, out var actual) ? Asm.GetManifestResourceStream(actual) : null;
}
