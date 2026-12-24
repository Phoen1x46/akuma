using System.Diagnostics;
using Akuma.Core.Setup;

namespace Akuma.Host;

/// <summary>
/// Installing and uninstalling Akuma. Runs before the main window: the Release build started from anywhere but
/// Program Files offers to install itself; «Удалить» in Windows «Приложения» runs Akuma.exe --uninstall.
/// </summary>
internal static class SetupFlow
{
    static readonly string DataDir = DataFolder.Root;
    // everything Akuma kept: this user's data, the 0.9.x folder, the NVIDIA download and the protection list
    // (the 0.9.x folder is removed separately: see RemoveOldData)
    static string[] DataDirs => [DataFolder.Root, DataFolder.SpareOfUser, Path.Combine(DataFolder.Shared, "downloads"), Path.Combine(DataFolder.Shared, "guard"), Path.Combine(DataFolder.Shared, "bin")];

    static string VersionText(Version v) => $"{v.Major}.{v.Minor}.{v.Build}";
    static Version Current => typeof(SetupFlow).Assembly.GetName().Version ?? new(0, 0, 0);

    /// <summary>The main Akuma (maybe hidden in the tray) holds this mutex: nothing of it can be replaced or removed then.</summary>
    static string? RunningProblem()
    {
        if (!Mutex.TryOpenExisting(Program.InstanceMutex, out var running))
        {
            // the mutex is per sign-in: Akuma of another user who is signed in too shows up only among the processes
            var paths = SetupPaths.Machine();
            using var own = Process.GetCurrentProcess();
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Installer.ExeName)))
                using (p)
                    // in this very session there may be the launcher, waiting for this window
                    if (p.SessionId != own.SessionId && Akuma.Core.Games.WindowsProbe.ImagePath((uint)p.Id) is { } path && Installer.IsInstalledCopy(path, paths))
                        return "Akuma запущена у другого пользователя Windows — закрой её там и нажми «Повторить»";
            return null;
        }
        running.Dispose();
        return "Akuma сейчас запущена — закрой её (значок в трее → «Выход») и нажми «Повторить»";
    }

    static void Start(SetupPaths p)
    {
        // not through the shell: it asks the user's registry how to open an .exe, and any program may have written an answer there
        try { Process.Start(new ProcessStartInfo(p.Exe) { UseShellExecute = false, WorkingDirectory = p.InstallDir })?.Dispose(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            ErrorLog.Write(ex);
            MessageBox.Show($"Не удалось запустить Akuma из {p.Exe}. Попробуй открыть её из «Пуска».", "Akuma",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>True when this process should end here (installed and started, or the window was closed); false — run as is.</summary>
    public static bool OfferInstall(bool preview = false)
    {
        var p = SetupPaths.Machine();
        if (!preview && Installer.IsInstalledCopy(Environment.ProcessPath!, p)) return false;
        Version? installed = Version.TryParse(Installer.InstalledVersion(p, new UninstallEntry()), out var v) ? v : null;
        var offer = Installer.Decide(Current, installed, installed is not null && Installer.IsNewerBuild(Environment.ProcessPath!, p));
        if (offer == Offer.OpenInstalled && !preview)
        {
            Start(p);
            return true;
        }

        bool update = offer == Offer.Update;
        using var form = new SetupWindow(
            update ? $"Обновить Akuma до {VersionText(Current)}?" : "Установить Akuma на этот компьютер?",
            update
                ? (VersionText(installed!) == VersionText(Current)
                    ? $"Это исправленная сборка {VersionText(Current)} — новее установленной. Настройки, история игр, печати и журналы откатов останутся."
                    : $"Сейчас установлена версия {VersionText(installed!)}. Настройки, история игр, печати и журналы откатов останутся.")
                : $"Akuma появится в «Пуске», а сама программа будет в папке {p.InstallDir}. Удалить её можно как любую программу: «Параметры» → «Приложения».",
            null,
            "Ярлык на рабочем столе", !update || File.Exists(Path.Combine(p.DesktopDir, "Akuma.lnk")),
            update ? "Обновить" : "Установить", "Запустить без установки",
            desktop => preview ? null : RunningProblem() ?? Do(() => Installer.Install(Environment.ProcessPath!, p, desktop, VersionText(Current), new UninstallEntry())));
        var result = form.ShowDialog();
        if (result == DialogResult.OK && !preview) Start(p);
        return result != DialogResult.Ignore;
    }

    /// <summary>Akuma.exe --uninstall: what Windows «Приложения» → «Удалить» runs.</summary>
    public static int Uninstall(bool preview = false)
    {
        var p = SetupPaths.Machine();
        if (!preview && Installer.InstalledVersion(p, new UninstallEntry()) is null && !Directory.Exists(p.InstallDir))
        {
            MessageBox.Show("Akuma не установлена на этом компьютере.", "Akuma", MessageBoxButtons.OK, MessageBoxIcon.Information);
            new UninstallEntry().Delete(); // a line left behind in «Приложения» goes too
            return 0;
        }

        string? removeDir = null, dataLeft = null;
        using var form = new SetupWindow(
            "Удалить Akuma?",
            $"Будут удалены программа (папка {p.InstallDir}), её ярлыки, автозапуск и строка в «Приложениях».",
            "Твики, автозагрузка, службы и профили NVIDIA, изменённые Akuma, останутся как есть. Чтобы вернуть их, сначала открой Akuma и нажми «Откатить».",
            $"Удалить также историю игр, печати, журналы откатов и настройки ({DataDir})", false,
            "Удалить", "Отмена",
            withData => preview ? null : RunningProblem() ?? Do(() =>
            {
                try { Autostart.RemoveAll(p.Exe); }
                catch (Exception ex) { ErrorLog.Write(ex); } // Task Scheduler switched off: Akuma must still be removable
                removeDir = Installer.Uninstall(p, new UninstallEntry());
                if (withData && !RemoveOldData()) dataLeft = DataFolder.Old;
                if (withData)
                    foreach (var dir in DataDirs.Where(Directory.Exists))
                    {
                        // best effort: WebView2 helpers may still hold a file for a few seconds — the program is removed anyway
                        try { Directory.Delete(dir, recursive: true); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            ErrorLog.Write(ex);
                            dataLeft = dir;
                        }
                    }
                if (withData)
                    try { Directory.Delete(DataFolder.Spare); } // only an empty one: another user's data may be there
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }));
        if (form.ShowDialog() == DialogResult.OK && !preview)
            MessageBox.Show(dataLeft is null ? "Akuma удалена." : $"Akuma удалена. Часть данных была занята — удали папку вручную: {dataLeft}",
                "Akuma", MessageBoxButtons.OK, MessageBoxIcon.Information);
        if (removeDir is not null)
        {
            // this exe runs from that folder: cmd keeps trying until we have exited and the folder is gone
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Installer.RemoveFolderCommand(removeDir, p))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Environment.SystemDirectory,
            })?.Dispose();
        }
        return 0;
    }

    /// <summary>
    /// The user's own folder is writable by any program, so it is emptied by handle (see HandleDelete) and not by path:
    /// a subfolder swapped for a link must not lead an administrator's deletion elsewhere.
    /// </summary>
    static bool RemoveOldData()
    {
        if (!Directory.Exists(DataFolder.Old)) return true;
        try
        {
            Akuma.Core.Cleaning.Cleaner.Clean(new("data", [DataFolder.Old], TimeSpan.Zero, false), DateTime.UtcNow.AddMinutes(1));
            Directory.Delete(DataFolder.Old); // only when nothing is left in it
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ErrorLog.Write(ex); return false; }
    }

    /// <summary>Null when the work is done, otherwise what to tell the user (in Russian).</summary>
    static string? Do(Action work)
    {
        try
        {
            work();
            return null;
        }
        catch (InvalidOperationException ex) { return ex.Message; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            ErrorLog.Write(ex);
            return "Windows не дала доступ к папке или реестру. Подробности — в error.log";
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception)
        {
            ErrorLog.Write(ex);
            return "Windows не смогла создать ярлык или запустить команду. Подробности — в error.log";
        }
    }
}

/// <summary>One small window in Akuma's style: a crimson band, a question, a checkbox and two buttons.</summary>
internal sealed class SetupWindow : Form
{
    static readonly Color Paper = Color.FromArgb(0xE9, 0xE8, 0xE6);
    static readonly Color Ink = Color.FromArgb(0x0E, 0x0E, 0x10);
    static readonly Color Muted = Color.FromArgb(0x6B, 0x6A, 0x6E);
    static readonly Color Crimson = Color.FromArgb(0xB3, 0x12, 0x1B);

    readonly Label _status;
    readonly Button _yes, _no;

    /// <param name="act">Runs off the UI thread with the checkbox state; returns null on success or the message to show.</param>
    public SetupWindow(string title, string text, string? warning, string check, bool checkedByDefault, string yes, string no,
        Func<bool, string?> act)
    {
        SuspendLayout(); // scaling to the screen's DPI is applied when layout resumes
        Text = "Akuma";
        Icon = MainForm.LoadIcon();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96f, 96f); // sizes below are for 100 %: WinForms scales them to the screen (175 % and so on)
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Paper;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 10f);
        ClientSize = new Size(680, 300);

        var band = new Panel { Dock = DockStyle.Left, Width = 140, BackColor = Crimson };
        band.Controls.Add(new Label
        {
            Text = "悪魔", ForeColor = Color.White, Font = new Font("Segoe UI", 34f, FontStyle.Bold), Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
        });

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 20, 24, 16), ColumnCount = 1 };
        var head = new Label { Text = title, AutoSize = true, MaximumSize = new Size(490, 0), Font = new Font("Segoe UI Semibold", 14f), Margin = new Padding(0, 0, 0, 10) };
        var about = new Label { Text = text, AutoSize = true, MaximumSize = new Size(490, 0), Margin = new Padding(0, 0, 0, 8) };
        var warn = new Label
        {
            Text = warning ?? "", Visible = warning is not null, AutoSize = true, MaximumSize = new Size(490, 0), ForeColor = Crimson,
            Margin = new Padding(0, 0, 0, 8),
        };
        // a long checkbox text wraps only with a fixed size
        bool longCheck = check.Length > 50;
        var box = new CheckBox
        {
            Text = check, Checked = checkedByDefault, AutoSize = !longCheck, Size = new Size(490, longCheck ? 62 : 24),
            CheckAlign = ContentAlignment.TopLeft, TextAlign = ContentAlignment.TopLeft, Margin = new Padding(0, 4, 0, 6),
        };
        _status = new Label { AutoSize = true, MaximumSize = new Size(490, 0), ForeColor = Crimson, Margin = new Padding(0, 0, 0, 6) };

        _yes = new Button { Text = yes, AutoSize = true, MinimumSize = new Size(130, 34), BackColor = Crimson, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        _yes.FlatAppearance.BorderSize = 0;
        _no = new Button { Text = no, AutoSize = true, MinimumSize = new Size(110, 34), FlatStyle = FlatStyle.Flat, Margin = new Padding(10, 3, 3, 3) };
        _no.FlatAppearance.BorderColor = Ink;
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        buttons.Controls.AddRange([_yes, _no]);

        body.Controls.AddRange([head, about, warn, box, _status, buttons]);
        Controls.Add(body);
        Controls.Add(band);
        AcceptButton = _yes;
        ResumeLayout(false);
        PerformLayout();

        // «Запустить без установки» / «Отмена»: Ignore when it means «go on without installing», Cancel when it means «do nothing»
        _no.Click += (_, _) => { DialogResult = no == "Отмена" ? DialogResult.Cancel : DialogResult.Ignore; };
        bool working = false;
        FormClosing += (_, e) => e.Cancel = working; // closing now would stop the copy or the removal halfway
        _yes.Click += async (_, _) =>
        {
            working = true;
            _yes.Enabled = _no.Enabled = box.Enabled = false;
            _status.ForeColor = Muted;
            _status.Text = "Минутку…";
            bool state = box.Checked;
            string? problem;
            try { problem = await Task.Run(() => act(state)); }
            catch (Exception ex) { ErrorLog.Write(ex); problem = "Не получилось: " + ex.Message; } // the window must not stay locked
            working = false;
            if (problem is null)
            {
                DialogResult = DialogResult.OK;
                return;
            }
            _status.ForeColor = Crimson;
            _status.Text = problem;
            _yes.Text = "Повторить";
            _yes.Enabled = _no.Enabled = box.Enabled = true;
            Fit();
        };
        void Fit() => ClientSize = new Size(ClientSize.Width, Math.Max(ClientSize.Height, body.PreferredSize.Height));
        Load += (_, _) => Fit();
    }
}
