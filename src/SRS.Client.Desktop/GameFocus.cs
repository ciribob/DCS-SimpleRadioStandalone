using System;
using System.Diagnostics;
using SRS.Protocol;

namespace SRS.Client.Desktop;

/// <summary>A click on an overlay takes the keyboard away from DCS. It gets it back when the overlay is left alone.</summary>
public sealed class GameFocus
{
    private static readonly TimeSpan After = TimeSpan.FromSeconds(2);
    private long _lastUse;

    /// <summary>The user is doing something with the overlay.</summary>
    public void Used()
    {
        _lastUse = MonotonicClock.Ticks;
    }

    /// <summary>To be called all the time.</summary>
    /// <param name="overlay">The handle of its window.</param>
    /// <param name="isPointerOver">Whether the mouse is on it.</param>
    public void Return(nint overlay, bool isPointerOver)
    {
        if (!OperatingSystem.IsWindows()) return;

        if (isPointerOver || ForegroundWindow.Get() != overlay)
        {
            Used();
            return;
        }

        if (TimeSpan.FromTicks(MonotonicClock.Ticks - _lastUse) <= After) return;

        if (Process.GetProcessesByName("dcs") is [var game, ..]) ForegroundWindow.Set(game);
    }
}
