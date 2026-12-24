using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

/// <summary>
///     For warnings a remote machine can provoke as often as it likes: lets one through per interval and counts the
///     ones it holds back, so that the log does not fill up (or push everything else out when it is rotated).
/// </summary>
internal sealed class LogThrottle
{
    private readonly long _intervalMs;
    private readonly object _lock = new();
    private long? _lastMs;
    private int _heldBack;

    public LogThrottle(long intervalMs)
    {
        _intervalMs = intervalMs;
    }

    /// <summary>
    ///     True if the warning should be written now; <paramref name="heldBack" /> is then how many were not written
    ///     since the previous one.
    /// </summary>
    public bool TryTake(long nowMs, out int heldBack)
    {
        lock (_lock)
        {
            if (_lastMs.HasValue && nowMs - _lastMs.Value < _intervalMs)
            {
                _heldBack++;
                heldBack = 0;
                return false;
            }

            _lastMs = nowMs;
            heldBack = _heldBack;
            _heldBack = 0;
            return true;
        }
    }

    /// <summary>Writes the message unless it is held back, saying how many were since the previous one.</summary>
    public void Write(Action<string> log, string message)
    {
        if (TryTake(Environment.TickCount64, out var heldBack))
            log(heldBack > 0 ? $"{message} ({heldBack} more since the last warning)" : message);
    }
}

/// <summary>The lines ServerSync holds back when repeated, one limit for each kind.</summary>
internal enum LogKind
{
    AcceptError,
    BannedClient,
    ForeignGuid,
    RemoteGateway,
    HandlingError,
    InvalidClient,
    OtherAddress,
    OversizedMessage,
    SendError,
    SlowClient,
    SocketError,
    UnknownClientGone,
    UnknownType,
    Unversioned,
    UnsupportedVersion
}
