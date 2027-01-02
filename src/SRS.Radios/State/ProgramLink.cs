using System;
using System.Threading;
using SRS.Protocol;

namespace SRS.Radios.State;

/// <summary>
///     Whether a program that reports about the player is still there. Programs only stop sending, so it counts as gone
///     when nothing came for a while.
/// </summary>
public sealed class ProgramLink(TimeSpan timeout)
{
    private const long Never = long.MinValue;
    private long _lastSeen = Never;
    private string? _name;

    /// <summary>An adapter waits for this program, so without it the game isn't fully connected.</summary>
    public bool IsExpected { get; set; }

    public bool IsConnected => Volatile.Read(ref _lastSeen) >= MonotonicClock.Ticks - timeout.Ticks;

    /// <summary>What the program calls itself. Null if it isn't there or didn't say.</summary>
    public string? Name => IsConnected ? _name : null;

    /// <summary>Something came from the program. It doesn't have to say its name every time.</summary>
    public void Seen(string? name = null)
    {
        if (!IsConnected) _name = null;
        if (!string.IsNullOrEmpty(name)) _name = name;
        Volatile.Write(ref _lastSeen, MonotonicClock.Ticks);
    }

    public void Lost()
    {
        Volatile.Write(ref _lastSeen, Never);
    }
}
