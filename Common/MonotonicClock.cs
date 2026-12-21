using System;
using System.Diagnostics;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common;

/// <summary>
///     Ticks for measuring elapsed time and timeouts. Unlike DateTime.Now it never jumps when the clock changes
///     (daylight saving, time sync). It starts from the current time, so 0 or -1 still mean "long ago", but it must
///     not be compared with a DateTime.
/// </summary>
public static class MonotonicClock
{
    private static readonly long StartTicks = DateTime.UtcNow.Ticks;
    private static readonly long StartTimestamp = Stopwatch.GetTimestamp();

    public static long Ticks => StartTicks + Stopwatch.GetElapsedTime(StartTimestamp).Ticks;
}