using System.Security.Principal;
using System.Text.Json;
using Akuma.Core.Bridge;
using Akuma.Core.Setup;

namespace Akuma.Host;

/// <summary>Akuma about itself: starting with Windows and new versions.</summary>
internal static class AppApi
{
    public sealed record OnParams(bool On);
    /// <param name="Problem">why Akuma cannot start with Windows here; null when it can</param>
    public sealed record AutostartView(bool On, string? Problem);
    public sealed record UpdateView(string? Latest, bool Newer);

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1 << 20 };
    static readonly string Exe = Installer.LauncherOf(Environment.ProcessPath!);

    static readonly string? OtherUser = Akuma.Core.SystemInfo.SessionUser.Other();

    /// <summary>The player has an ordinary account and typed an administrator's password: said at every start.</summary>
    public static string? OtherUserNotice => OtherUser is null ? null
        : $"В Windows вошёл «{OtherUser}», а Akuma запущена от имени «{Environment.UserName}». Игры записываются, но настройки «для пользователя», " +
          $"автозагрузка и очистка относятся к «{Environment.UserName}». Автозапуск Akuma в таком режиме не работает.";

    static AutostartView View() => new(Autostart.IsOn(Environment.UserName, Exe),
        // only the launcher: a task that started app\Akuma.exe itself would bring the user's variables back in
        !Exe.Equals(SetupPaths.Machine().Exe, StringComparison.OrdinalIgnoreCase) ? "Работает у установленной Akuma. Сейчас программа запущена без установки."
        : OtherUser is not null ? $"Не работает, пока в Windows входит «{OtherUser}», а Akuma запускается от имени «{Environment.UserName}»."
        : null);

    static AutostartView Set(bool on)
    {
        if (!on) Autostart.Disable(Environment.UserName);
        else if (View().Problem is { } problem) throw new InvalidOperationException(problem);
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
