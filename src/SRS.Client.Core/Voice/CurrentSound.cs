using System;
using NAudio.Wave;
using SRS.Protocol;

namespace SRS.Client.Core.Voice;

/// <summary>
///     After a time without a device, what was said meanwhile must not play: it would also keep everything behind it that
///     late.
/// </summary>
internal sealed class CurrentSound(ISampleProvider source, Action dropOld) : ISampleProvider
{
    private static readonly TimeSpan Break = TimeSpan.FromSeconds(1);
    private long _lastRead;

    public WaveFormat WaveFormat => source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        var now = MonotonicClock.Ticks;
        if (_lastRead != 0 && now - _lastRead > Break.Ticks) dropOld();
        _lastRead = now;
        return source.Read(buffer, offset, count);
    }
}
