using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Akuma.Core.Games;

namespace Akuma.Host.Games;

/// <summary>
/// Runs Intel's console PresentMon (embedded, MIT) for one process and turns its CSV into frames. ETW only: nothing is
/// injected into the game. The exe is unpacked to Program Files (writable by administrators only) and its SHA-256 is
/// checked right before every start while Akuma holds it open, so nobody can swap it in between.
/// </summary>
internal sealed class PresentMonRunner : IFrameFeed
{
    public const string Version = "2.6.1";
    private const string Sha256 = "809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a";
    private const string SessionName = "AkumaCapture";
    private const int ExitAccessDenied = 6;

    private static readonly string ToolPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Akuma", "tools", $"PresentMon-{Version}.exe");

    /// <summary>How many times PresentMon was started (shown by games.status in Debug builds).</summary>
    public int Launches { get; private set; }

    /// <summary>Why the last capture ended: after Idle or WindowGone the game may come back and be recorded again.</summary>
    public CaptureStop LastStop { get; private set; }

    /// <summary>PresentMon could not be started at all (an antivirus, a policy).</summary>
    public event Action? Blocked;

    private Task _cleanup = Task.CompletedTask;

    public async Task<FeedResult> RunAsync(int pid, Action<string, Frame> onFrame, CancellationToken ct)
    {
        LastStop = CaptureStop.Other;
        await _cleanup; // the last capture's session is closed by name: it must not close this one
        FileStream? pinned;
        try { pinned = Unpack(); }
        catch (UnauthorizedAccessException) { return FeedResult.NeedsAdmin; } // Program Files needs administrator rights
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            ErrorLog.Write(ex);
            return FeedResult.Failed;
        }
        if (pinned is null) return FeedResult.Failed; // a development build without tools\PresentMon.exe

        using (pinned)
        {
            Process game;
            try { game = Process.GetProcessById(pid); }
            catch (ArgumentException) { return FeedResult.Ended; }
            using var target = game;
            using var capture = CancellationTokenSource.CreateLinkedTokenSource(ct);
            ct = capture.Token;
            Process started;
            try
            {
                started = Start("--process_id", pid.ToString(CultureInfo.InvariantCulture), "--output_stdout",
                    "--no_console_stats", "--v2_metrics", "--no_track_input", "--terminate_on_proc_exit",
                    "--session_name", SessionName, "--stop_existing_session");
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
            {
                ErrorLog.Write(ex);
                Blocked?.Invoke();
                return FeedResult.Failed;
            }
            using var proc = started;
            Launches++;
            var lastFrame = new[] { Stopwatch.GetTimestamp() };
            var watch = WatchGameAsync(target, capture, () => Stopwatch.GetElapsedTime(Volatile.Read(ref lastFrame[0])));
            // A pipe read can remain blocked even after cancellation. Close its writer too.
            using var registration = ct.Register(() =>
            {
                try { proc.Kill(); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception ex) { ErrorLog.Write(ex); }
            });
            var stderr = proc.StandardError.ReadToEndAsync(CancellationToken.None);
            var csv = new PresentMonCsv();
            bool header = false;
            try
            {
                while (await proc.StandardOutput.ReadLineAsync(ct) is { } line)
                {
                    if (!header) { header = csv.TryHeader(line); continue; }
                    if (csv.TryParse(line, out var chain, out var frame))
                    {
                        Volatile.Write(ref lastFrame[0], Stopwatch.GetTimestamp());
                        onFrame(chain, frame);
                    }
                }
                await proc.WaitForExitAsync(ct);
                ct.ThrowIfCancellationRequested();
            }
            catch (Exception ex) when (ct.IsCancellationRequested && ex is OperationCanceledException or IOException)
            {
                Stop(proc);
                return FeedResult.Ended;
            }
            catch
            {
                Stop(proc); // never leave PresentMon running behind a failed recording
                throw;
            }

            finally
            {
                registration.Dispose();
                capture.Cancel();
                LastStop = await watch;
            }
            var error = await stderr;
            if (header) return FeedResult.Ended;
            if (proc.ExitCode == ExitAccessDenied || error.Contains("access denied", StringComparison.OrdinalIgnoreCase))
                return FeedResult.NeedsAdmin;
            ErrorLog.Write(new InvalidOperationException($"PresentMon exit {proc.ExitCode}: {error.Trim()}"));
            return FeedResult.Failed;
        }
    }

    /// <summary>No frames for this long while the game is not in front: it only left a window behind (exit dialog, crash box).</summary>
    internal static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(3);
    /// <summary>Another game in front for this long: the one left drawing in the background makes room for it.</summary>
    private static readonly TimeSpan OtherGameLimit = TimeSpan.FromMinutes(1);

    private static async Task<CaptureStop> WatchGameAsync(Process game, CancellationTokenSource capture, Func<TimeSpan> sinceFrame)
    {
        // GameDetector confirmed a foreground window before PresentMon started.
        // It may have closed already when we make the first poll.
        bool HasWindow() => WindowsProbe.HasVisibleWindow(game.Id);
        bool InFront() => WindowsProbe.IsForeground(game.Id);
        using var probe = new WindowsProbe();
        var detector = new GameDetector();
        bool OtherGame()
        {
            var w = InFront() ? null : probe.Foreground(); // the probe reads GPU counters: not while the game itself is in front
            return detector.Update(w, DateTimeOffset.UtcNow) is int other && other != game.Id;
        }
        try
        {
            return await CaptureLifetime.WatchAsync(() => game.HasExited, HasWindow, capture,
                TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(15), seenWindow: true, sinceFrame, InFront, IdleLimit, OtherGame, OtherGameLimit);
        }
        catch (InvalidOperationException) { capture.Cancel(); return CaptureStop.Other; }
        catch (System.ComponentModel.Win32Exception ex)
        {
            // Protected games may deny handle access. Keep checking PID existence.
            ErrorLog.Write(ex);
            return await CaptureLifetime.WatchAsync(() =>
            {
                try { using var p = Process.GetProcessById(game.Id); return false; }
                catch (ArgumentException) { return true; }
            }, HasWindow, capture, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(15), seenWindow: true, sinceFrame, InFront, IdleLimit, OtherGame, OtherGameLimit);
        }
    }

    private static Process Start(params string[] args)
    {
        var psi = new ProcessStartInfo(ToolPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(ToolPath)!,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        return Process.Start(psi) ?? throw new IOException("PresentMon did not start");
    }

    /// <summary>
    /// Kills the capture and closes its ETW session, which would otherwise outlive the killed process. The closing is not waited for:
    /// it takes up to 5 s, and at a Windows shutdown the match must be saved first.
    /// </summary>
    private void Stop(Process proc)
    {
        try { if (!proc.HasExited) proc.Kill(); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception ex) { ErrorLog.Write(ex); }
        try
        {
            var cleanup = Start("--terminate_existing_session", "--session_name", SessionName);
            _cleanup = Task.Run(() => { using (cleanup) cleanup.WaitForExit(5000); });
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception) { ErrorLog.Write(ex); }
    }

    /// <summary>Unpacks the embedded exe when missing or different, then returns it opened for reading only.</summary>
    private static FileStream? Unpack()
    {
        using var embedded = typeof(PresentMonRunner).Assembly.GetManifestResourceStream("PresentMon.exe");
        if (embedded is null) return null;

        Directory.CreateDirectory(Path.GetDirectoryName(ToolPath)!);
        if (!File.Exists(ToolPath) || !HashMatches(ToolPath))
        {
            using var file = new FileStream(ToolPath, FileMode.Create, FileAccess.Write, FileShare.None);
            embedded.CopyTo(file);
        }

        var pinned = new FileStream(ToolPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!Convert.ToHexString(SHA256.HashData(pinned)).Equals(Sha256, StringComparison.OrdinalIgnoreCase))
        {
            pinned.Dispose();
            throw new InvalidDataException("PresentMon.exe does not match its SHA-256");
        }
        return pinned;
    }

    private static bool HashMatches(string path)
    {
        using var f = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(f)).Equals(Sha256, StringComparison.OrdinalIgnoreCase);
    }
}
