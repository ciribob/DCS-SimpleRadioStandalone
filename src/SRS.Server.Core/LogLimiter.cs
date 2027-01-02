using System;
using System.Collections.Generic;
using NLog;
using SRS.Protocol;

namespace SRS.Server.Core;

/// <summary>
///     For what others can cause as often as they like: writes one line of each kind a minute, with how many it left out,
///     so that nobody can fill the log.
/// </summary>
internal sealed class LogLimiter(Logger logger)
{
    private readonly Dictionary<string, (long WrittenAt, int LeftOut)> _kinds = new();

    public void Write(LogLevel level, string kind, string message, Exception? exception = null)
    {
        int leftOut;
        lock (_kinds)
        {
            var now = MonotonicClock.Ticks;
            if (_kinds.TryGetValue(kind, out var last) && now - last.WrittenAt < TimeSpan.TicksPerMinute)
            {
                _kinds[kind] = (last.WrittenAt, last.LeftOut + 1);
                return;
            }

            leftOut = last.LeftOut;
            if (_kinds.Count >= 1000) _kinds.Clear(); // some kinds have an address in them
            _kinds[kind] = (now, 0);
        }

        logger.Log(level, exception, leftOut == 0 ? message : $"{message} (and {leftOut} more like this)");
    }

    public void Warn(string kind, string message)
    {
        Write(LogLevel.Warn, kind, message);
    }
}
