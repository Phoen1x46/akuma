using System.Diagnostics;

namespace Akuma.Core.Games;

/// <summary>Why a capture ended. After <see cref="Idle"/> or <see cref="WindowGone"/> the game may still be running and be played again.</summary>
public enum CaptureStop { Other, Exited, Idle, WindowGone }

/// Independent of CSV reads: a silent capture must not survive its game.
public static class CaptureLifetime
{
    /// <param name="sinceFrame">time since the game last presented a frame; with <paramref name="idleLimit"/> it ends a capture
    /// that a leftover window (an exit dialog, a crash box) would otherwise keep alive forever — unless the game is in front.</param>
    /// <param name="otherGame">another game is being played now: after <paramref name="otherLimit"/> of it this capture ends,
    /// or a game left drawing in the background would keep the new match from being recorded</param>
    public static async Task<CaptureStop> WatchAsync(Func<bool> exited, Func<bool> hasWindow,
        CancellationTokenSource capture, TimeSpan interval, TimeSpan grace, bool seenWindow = false,
        Func<TimeSpan>? sinceFrame = null, Func<bool>? inFront = null, TimeSpan? idleLimit = null,
        Func<bool>? otherGame = null, TimeSpan? otherLimit = null)
    {
        long? missingSince = null, otherSince = null;
        var stop = CaptureStop.Other;
        try
        {
            while (!capture.IsCancellationRequested)
            {
                if (exited()) { stop = CaptureStop.Exited; break; }
                if (sinceFrame is not null && idleLimit is { } idle && sinceFrame() >= idle && !(inFront?.Invoke() ?? false)) { stop = CaptureStop.Idle; break; }
                if (otherGame?.Invoke() != true) otherSince = null;
                else
                {
                    otherSince ??= Stopwatch.GetTimestamp();
                    if (otherLimit is { } other && Stopwatch.GetElapsedTime(otherSince.Value) >= other) { stop = CaptureStop.Idle; break; }
                }
                if (hasWindow())
                {
                    seenWindow = true;
                    missingSince = null;
                }
                else if (seenWindow)
                {
                    // Minimized windows still have a handle. Allow recreation on mode changes.
                    missingSince ??= Stopwatch.GetTimestamp();
                    if (Stopwatch.GetElapsedTime(missingSince.Value) >= grace) { stop = CaptureStop.WindowGone; break; }
                }
                await Task.Delay(interval, capture.Token).ConfigureAwait(false);
            }
            capture.Cancel();
        }
        catch (OperationCanceledException) when (capture.IsCancellationRequested) { }
        return stop;
    }
}
