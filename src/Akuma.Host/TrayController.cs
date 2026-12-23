namespace Akuma.Host;

internal sealed class TrayController : IDisposable
{
    private readonly NotifyIcon _icon;
    private bool _hintShown;

    public TrayController(Icon icon, Action open, Action exit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Открыть Akuma", null, (_, _) => open());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => exit());

        // when Explorer restarts it tells every program to put its tray icon back, but Windows does not let an ordinary
        // program's message through to an elevated one: without this Akuma would stay without an icon, and without «Выход»
        ChangeWindowMessageFilter(RegisterWindowMessageW("TaskbarCreated"), 1 /* MSGFLT_ADD */);

        _icon = new NotifyIcon
        {
            Icon = icon,
            Text = "Akuma — демон на страже",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => open();
        _icon.BalloonTipClicked += (_, _) => open();
    }

    /// <summary>A menu item with a check mark (above «Выход»); the mark is read each time the menu opens.</summary>
    public void AddToggle(string text, Func<bool> isOn, Action toggle)
    {
        var item = new ToolStripMenuItem(text, null, (_, _) => toggle());
        var menu = _icon.ContextMenuStrip!;
        menu.Items.Insert(1, item);
        menu.Opening += (_, _) => item.Checked = isOn();
    }

    /// <summary>Tells the user once per run that Akuma keeps watching from the tray.</summary>
    public void HintHidden()
    {
        if (_hintShown) return;
        _hintShown = true;
        _icon.ShowBalloonTip(3000, "Akuma в трее", "Демон продолжает следить за играми. Двойной клик — открыть.", ToolTipIcon.None);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string name);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ChangeWindowMessageFilter(uint message, uint flag);

    public void Warn(string title, string text)
    {
        if (!_disposed) _icon.ShowBalloonTip(10_000, title, text, ToolTipIcon.Warning);
    }

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return; // ExitApp and FormClosed may both get here
        _disposed = true;
        _icon.Visible = false;
        _icon.Dispose();
    }
}
