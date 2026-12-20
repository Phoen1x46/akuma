using Akuma.Core.Games;

namespace Akuma.Core.Tests;

public class CaptureLifetimeTests
{
    [Fact]
    public async Task RealProcessExitStopsCaptureEvenWithoutAWindow()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var capture = new CancellationTokenSource();
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/d /q")
        {
            UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true
        })!;
        var watch = CaptureLifetime.WatchAsync(() => process.HasExited, () => false, capture,
            TimeSpan.FromMilliseconds(10), TimeSpan.Zero);
        process.StandardInput.Close();
        await watch.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(process.HasExited);
        Assert.True(capture.IsCancellationRequested);
    }

    [Fact]
    public async Task ConfirmedWindowAlreadyGoneAtFirstPoll()
    {
        using var capture = new CancellationTokenSource();
        var stop = await CaptureLifetime.WatchAsync(() => false, () => false, capture,
            TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(10), seenWindow: true)
            .WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(capture.IsCancellationRequested);
        Assert.Equal(CaptureStop.WindowGone, stop); // the game may still show a window later and be recorded again
    }

    [Fact]
    public async Task ExitCancelsSilentCapture()
    {
        using var capture = new CancellationTokenSource();
        int polls = 0;
        var stop = await CaptureLifetime.WatchAsync(() => ++polls == 3, () => true, capture,
            TimeSpan.FromMilliseconds(1), TimeSpan.FromSeconds(15)).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(capture.IsCancellationRequested);
        Assert.Equal(CaptureStop.Exited, stop);
    }

    [Fact]
    public async Task WindowRecreationResetsGraceAndPermanentLossStopsCapture()
    {
        using var capture = new CancellationTokenSource();
        int polls = 0;
        await CaptureLifetime.WatchAsync(() => false, () => ++polls is 1 or 3, capture,
            TimeSpan.FromMilliseconds(2), TimeSpan.FromMilliseconds(1)).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(polls >= 5);
        Assert.True(capture.IsCancellationRequested);
    }

    [Fact]
    public async Task NoFramesInTheBackgroundStopsCaptureHeldByALeftoverWindow()
    {
        using var capture = new CancellationTokenSource();
        var stop = await CaptureLifetime.WatchAsync(() => false, () => true, capture, TimeSpan.FromMilliseconds(2), TimeSpan.FromSeconds(15),
            seenWindow: true, sinceFrame: () => TimeSpan.FromMinutes(4), inFront: () => false, idleLimit: TimeSpan.FromMinutes(3))
            .WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(capture.IsCancellationRequested);
        Assert.Equal(CaptureStop.Idle, stop); // the game lives on: it may be recorded again once it is back in front
    }

    [Fact]
    public async Task NoFramesWhileTheGameIsInFrontKeepsRecording()
    {
        using var capture = new CancellationTokenSource();
        int polls = 0;
        await CaptureLifetime.WatchAsync(() => ++polls == 20, () => true, capture, TimeSpan.FromMilliseconds(1), TimeSpan.FromSeconds(15),
            seenWindow: true, sinceFrame: () => TimeSpan.FromMinutes(10), inFront: () => true, idleLimit: TimeSpan.FromMinutes(3))
            .WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(20, polls); // ended by the exit, not by the idle rule
    }
}
