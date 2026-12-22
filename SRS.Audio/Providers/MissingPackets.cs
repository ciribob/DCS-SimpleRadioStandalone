using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

/// <summary>
///     Leaves the place of a missing packet empty, so that what follows still comes at its time. The sound before it fades
///     out and the sound behind it fades in.
/// </summary>
internal sealed class MissingPackets
{
    /// <summary>10 ms. In steps as small as this, a packet that is only late can still be used.</summary>
    public const int Step = 480;

    private const int FadeOut = 480;
    private const int FadeIn = 240;

    // More than 200 ms isn't a lost packet: the radio was on another frequency, or out of range
    private const int Longest = 5 * 1920;

    // 80 ms, enough for one packet and what it is uneven by
    private const int Patience = 3840;

    // how far numbers can be ahead of the clock when packets only arrive unevenly
    private const int Ahead = 9600;

    private readonly float[] _tail = new float[FadeOut];
    private bool _fadeIn;
    private bool _numbersLie;
    private long _lastArrival;
    private long _silence = long.MaxValue / 2;
    private long _start;
    private long _startedAt;

    /// <summary>
    ///     Some programs might skip numbers without losing anything. Then the numbers run faster than time does, and gaps
    ///     mean nothing.
    /// </summary>
    /// <param name="end">Where the packet ends, by its number.</param>
    /// <param name="now">How much sound the device has asked for until now.</param>
    public void Arrived(long end, long now)
    {
        // another transmission, or somebody who starts counting again
        if (now - _lastArrival > Longest || end < _start)
        {
            _start = end;
            _startedAt = now;
        }
        else if (end - _start > now - _startedAt + Ahead)
        {
            _numbersLie = true;
        }

        _lastArrival = now;
    }

    /// <summary>How much silence there has to be before the next packet.</summary>
    public int Fill(long gap)
    {
        if (_numbersLie || gap <= 0 || gap > Longest) return 0;
        return (int)Math.Clamp(gap - _silence, 0, Step);
    }

    /// <summary>Sound that is played. It is changed right after a gap.</summary>
    public void Played(Span<float> sound)
    {
        if (_fadeIn)
        {
            var length = Math.Min(FadeIn, sound.Length);
            for (var i = 0; i < length; i++) sound[i] *= (i + 0.5f) / length;
            _fadeIn = false;
        }

        _silence = 0;
        if (sound.Length >= FadeOut)
        {
            sound[^FadeOut..].CopyTo(_tail);
            return;
        }

        _tail.AsSpan(sound.Length).CopyTo(_tail);
        sound.CopyTo(_tail.AsSpan(FadeOut - sound.Length));
    }

    /// <summary>Instead of sound. The last 10 ms go on backwards, so that there is no click.</summary>
    public void PlaySilence(Span<float> sound)
    {
        for (var i = 0; i < sound.Length; i++)
        {
            var at = _silence + i;
            sound[i] = at < FadeOut ? _tail[FadeOut - 1 - at] * (1 - (at + 0.5f) / FadeOut) : 0;
        }

        _silence += sound.Length;
        _fadeIn = true;
    }

    /// <summary>
    ///     There is nothing to play. For a moment that is probably a lost packet, and not the end of the transmission. The
    ///     radio must not play its tones then.
    /// </summary>
    /// <returns>Whether the transmission goes on, with silence.</returns>
    public bool PlayEnd(Span<float> sound)
    {
        if (_silence >= Patience)
        {
            _silence += sound.Length;
            return false;
        }

        PlaySilence(sound);
        return true;
    }
}