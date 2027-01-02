using System;
using System.Threading;
using SRS.Protocol;

namespace SRS.Server.Core;

/// <summary>How often somebody may do something: so many times at once, and so many times a second in the long run.</summary>
internal sealed class Allowance(int atOnce, int perSecond)
{
    private readonly Lock _lock = new();
    private double _left = atOnce;
    private long _at = MonotonicClock.Ticks;

    /// <summary>False if it is too often.</summary>
    public bool Take()
    {
        lock (_lock)
        {
            var now = MonotonicClock.Ticks;
            _left = Math.Min(atOnce, _left + (now - _at) * (double)perSecond / TimeSpan.TicksPerSecond);
            _at = now;
            if (_left < 1) return false;

            _left--;
            return true;
        }
    }
}
