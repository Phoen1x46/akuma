using System.Diagnostics;

namespace Akuma.Core.Games;

/// Independent of CSV reads: a silent capture must not survive its game.
public static class CaptureLifetime
{
    /// <param name="sinceFrame">time since the game last presented a frame; with <paramref name="idleLimit"/> it ends a capture
    /// that a leftover window (an exit dialog, a crash box) would otherwise keep alive forever — unless the game is in front.</param>
    /// <returns>true when the capture ended for lack of frames (the game may still be played later), false otherwise.</returns>
    public static async Task<bool> WatchAsync(Func<bool> exited, Func<bool> hasWindow,
        CancellationTokenSource capture, TimeSpan interval, TimeSpan grace, bool seenWindow = false,
        Func<TimeSpan>? sinceFrame = null, Func<bool>? inFront = null, TimeSpan? idleLimit = null)
    {
        long? missingSince = null;
        bool idleStop = false;
        try
        {
            while (!capture.IsCancellationRequested)
            {
                if (exited()) break;
                if (sinceFrame is not null && idleLimit is { } idle && sinceFrame() >= idle && !(inFront?.Invoke() ?? false)) { idleStop = true; break; }
                if (hasWindow())
                {
                    seenWindow = true;
                    missingSince = null;
                }
                else if (seenWindow)
                {
                    // Minimized windows still have a handle. Allow recreation on mode changes.
                    missingSince ??= Stopwatch.GetTimestamp();
                    if (Stopwatch.GetElapsedTime(missingSince.Value) >= grace) break;
                }
                await Task.Delay(interval, capture.Token).ConfigureAwait(false);
            }
            capture.Cancel();
        }
        catch (OperationCanceledException) when (capture.IsCancellationRequested) { }
        return idleStop;
    }
}
