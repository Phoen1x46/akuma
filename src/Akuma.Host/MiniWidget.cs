using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.Json;
using Akuma.Core.Games;
using Akuma.Core.Telemetry;

namespace Akuma.Host;

/// <summary>
/// A small always-on-top plate: FPS of the recorded game, 1 % low, GPU temperature and CPU load. Native, without
/// WebView2, so it costs next to nothing and lives on while the main window is in the tray. It is a normal window,
/// not an overlay: exclusive fullscreen covers it, so it is meant for a second monitor or a game in a window.
/// </summary>
internal sealed class MiniWidget : Form
{
    private sealed record Saved(int X, int Y, bool On);

    private static readonly string SettingsPath = Path.Combine(
        DataFolder.Root, "widget.json");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly Color Plate = Color.FromArgb(0x0E, 0x0E, 0x10);
    private static readonly Color Crimson = Color.FromArgb(0xB3, 0x12, 0x1B);
    private static readonly Color Ember = Color.FromArgb(0xE0, 0x34, 0x2B);
    private static readonly Color Muted = Color.FromArgb(0x9B, 0x97, 0x9D);
    private static readonly Color Ink = Color.FromArgb(0xF2, 0xF0, 0xEE);

    private readonly Func<LiveStatus?> _live;
    private readonly Lazy<TelemetryService> _telemetry;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private Font? _big, _mid, _small;
    private int _fontDpi;
    private bool _sampling;
    private Point? _savedAt;
    private string _fps = "—", _game = "нет игры", _line = "…";

    public bool On { get; private set; }
    public event Action<bool>? Changed;

    public MiniWidget(Func<LiveStatus?> live, Func<TelemetryService> telemetry)
    {
        _live = live;
        _telemetry = new Lazy<TelemetryService>(telemetry);
        Text = "Akuma — мини-виджет";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Plate;
        DoubleBuffered = true;
        Cursor = Cursors.SizeAll;
        _timer.Tick += async (_, _) => await RefreshAsync();

        var saved = LoadSaved();
        On = saved?.On ?? false;
        if (saved is not null) _savedAt = new Point(saved.X, saved.Y);
    }

    /// <summary>Shows or hides the plate and remembers the choice; returns the new state.</summary>
    public bool Toggle()
    {
        SetOn(!On);
        return On;
    }

    public void SetOn(bool on)
    {
        On = on;
        if (on) ShowPlate();
        else
        {
            _timer.Stop();
            Hide();
        }
        Save();
        Changed?.Invoke(on);
    }

    /// <summary>Called once at start: the plate comes back if it was on when Akuma closed.</summary>
    public void Restore()
    {
        if (On) ShowPlate();
    }

    private void ShowPlate()
    {
        Size = new Size(LogicalToDeviceUnits(300), LogicalToDeviceUnits(96));
        Location = OnScreen(_savedAt) ?? DefaultSpot();
        _savedAt = Location;
        // the scale of the monitor it stands on is known only now, once the window exists there
        _ = Handle;
        Size = new Size(LogicalToDeviceUnits(300), LogicalToDeviceUnits(96));
        ApplyShape();
        Show();
        _timer.Start();
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (_sampling || !On) return;
        _sampling = true;
        try
        {
            TelemetrySnapshot? s = null;
            try { s = await Task.Run(() => _telemetry.Value.Sample()); }
            catch (Exception ex) { ErrorLog.Write(ex); }
            var live = _live();
            _fps = live is null ? "—" : Math.Round(live.Fps).ToString("0");
            _game = live?.Game ?? "нет игры";
            string low = live is null ? "—" : Math.Round(live.Low1Fps).ToString("0");
            string temp = s?.Gpu?.TempC is { } t ? $"{t:0} °C" : "—";
            string cpu = s?.CpuLoadPct is { } c ? $"{c:0} %" : "—";
            _line = $"1 % {low}  ·  GPU {temp}  ·  CPU {cpu}";
            Invalidate();
        }
        finally { _sampling = false; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        EnsureFonts();
        var g = e.Graphics;
        int k(int v) => LogicalToDeviceUnits(v);
        using (var stripe = new SolidBrush(Crimson)) g.FillRectangle(stripe, 0, 0, k(6), Height);

        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        var fpsSize = TextRenderer.MeasureText(g, _fps, _big, Size.Empty, flags);
        TextRenderer.DrawText(g, _fps, _big, new Point(k(18), k(8)), Color.White, flags);
        int right = k(18) + fpsSize.Width + k(8);
        TextRenderer.DrawText(g, "FPS", _mid, new Point(right, k(14)), Ember, flags);
        TextRenderer.DrawText(g, _game, _mid, new Rectangle(right, k(36), Width - right - k(14), k(24)), Ink,
            flags | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _line, _small, new Point(k(18), k(68)), Muted, flags);
    }

    private void EnsureFonts()
    {
        if (_fontDpi == DeviceDpi && _big is not null) return;
        _big?.Dispose(); _mid?.Dispose(); _small?.Dispose();
        _fontDpi = DeviceDpi;
        float px(float v) => v * DeviceDpi / 96f;
        _big = Pick("Bahnschrift SemiBold SemiConden", "Segoe UI Semibold", px(50));
        _mid = Pick("Bahnschrift SemiCondensed", "Segoe UI", px(17));
        _small = Pick("Bahnschrift SemiCondensed", "Segoe UI", px(14));
    }

    /// <summary>Bahnschrift ships with Windows 10 and 11; Segoe UI if a trimmed system lacks it.</summary>
    private static Font Pick(string family, string fallback, float px)
    {
        try
        {
            var font = new Font(family, px, FontStyle.Regular, GraphicsUnit.Pixel);
            if (font.Name.Equals(family, StringComparison.OrdinalIgnoreCase)) return font; // GDI+ substitutes silently
            font.Dispose();
        }
        catch (ArgumentException) { }
        return new Font(fallback, px, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    /// <summary>The chamfered plate of the app: top-left and bottom-right corners cut.</summary>
    private void ApplyShape()
    {
        int c = LogicalToDeviceUnits(12), w = Width, h = Height;
        using var path = new GraphicsPath();
        path.AddPolygon(new Point[] { new Point(c, 0), new Point(w, 0), new Point(w, h - c), new Point(w - c, h), new Point(0, h), new Point(0, c) });
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Size = new Size(LogicalToDeviceUnits(300), LogicalToDeviceUnits(96));
        ApplyShape();
        Invalidate();
    }

    // drag anywhere: let Windows move the window as if the plate were its title bar
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture();
        SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, 2 /* HTCAPTION */, 0);
        _savedAt = Location; // the move loop has finished here
        Save();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true; // Alt+F4 on the plate just turns it off
            SetOn(false);
            return;
        }
        base.OnFormClosing(e);
    }

    protected override bool ShowWithoutActivation => true; // never steal focus from the game

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80 /* WS_EX_TOOLWINDOW: not in Alt+Tab */ | 0x08000000 /* WS_EX_NOACTIVATE */ | 0x8 /* WS_EX_TOPMOST */;
            return cp;
        }
    }

    private Point? OnScreen(Point? at)
    {
        if (at is not { } p) return null;
        var rect = new Rectangle(p, Size);
        // at least a good part of the plate must be on some monitor (monitors change: laptop off the dock)
        return Screen.AllScreens.Any(s => Rectangle.Intersect(s.WorkingArea, rect) is { Width: > 40, Height: > 30 }) ? p : null;
    }

    private Point DefaultSpot()
    {
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        int m = LogicalToDeviceUnits(24);
        return new Point(area.Right - Width - m, area.Bottom - Height - m);
    }

    private static Saved? LoadSaved()
    {
        try { return File.Exists(SettingsPath) ? JsonSerializer.Deserialize<Saved>(File.ReadAllText(SettingsPath), Json) : null; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    private void Save()
    {
        try
        {
            var at = _savedAt ?? DefaultSpot();
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Saved(at.X, at.Y, On), Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ErrorLog.Write(ex); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _big?.Dispose(); _mid?.Dispose(); _small?.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, int wparam, int lparam);
}
