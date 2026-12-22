using System.Security.Principal;
using System.Text.Json;
using Akuma.Core.Bridge;
using Akuma.Core.Setup;

namespace Akuma.Host;

/// <summary>Akuma about itself: starting with Windows and new versions.</summary>
internal static class AppApi
{
    public sealed record OnParams(bool On);
    /// <param name="Available">only the installed copy may start with Windows (see <see cref="Autostart"/>)</param>
    public sealed record AutostartView(bool On, bool Available);
    public sealed record UpdateView(string? Latest, bool Newer);

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1 << 20 };
    static readonly string Exe = Environment.ProcessPath!;

    static AutostartView View() => new(Autostart.IsOn(Environment.UserName, Exe), Installer.IsInstalledCopy(Exe, SetupPaths.Machine()));

    static AutostartView Set(bool on)
    {
        if (!on) Autostart.Disable(Environment.UserName);
        else if (!View().Available) throw new InvalidOperationException("Автозапуск работает только у установленной Akuma: запусти скачанный файл и нажми «Установить»");
        else Autostart.Enable(Environment.UserName, WindowsIdentity.GetCurrent().User!.Value, Exe);
        return View();
    }

    static async Task<UpdateView> CheckAsync()
    {
        try
        {
            var latest = await UpdateCheck.LatestAsync(Http);
            return new(latest?.ToString(3), latest is not null && UpdateCheck.IsNewer(latest, typeof(AppApi).Assembly.GetName().Version!));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new InvalidOperationException("Не удалось связаться с GitHub. Проверь интернет и попробуй позже.");
        }
    }

    public static void Register(BridgeRouter router)
    {
        router.Register("app.autostart", () => Task.Run(View));
        router.Register<OnParams, AutostartView>("app.setAutostart", p => Task.Run(() => Set(p.On)));
        router.Register("app.checkUpdate", CheckAsync);
        router.Register("app.openReleases", () => { Shell.OpenUrl(UpdateCheck.ReleasesPage); return Task.FromResult(true); });
    }
}
