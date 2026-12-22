using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

/// <summary>
///     After packets were late once, everything behind them would play late until the transmission ends. This finds out how
///     much sound is waiting without being needed, and leaves it out where nobody speaks.
/// </summary>
internal sealed class CatchUp
{
    /// <summary>10 ms, what is left out at once.</summary>
    public const int Block = 480;

    // the least and the most that was waiting, for each half of a second. Three seconds together
    private const int Period = 24000;

    // between 3 and 48 seconds without a hole
    private const long Shortest = 3 * 48000;
    private const long Longest = 16 * Shortest;

    // after 400 ms without sound it is another transmission
    private const int NewTransmission = 19200;

    // what always stays, because devices don't ask for sound at exact times
    private const int Reserve = 2 * Block;

    // so much changes also on a perfect connection: a packet at once, and what the device takes
    private const int Usual = 5 * Block;
    private readonly long[] _least = new long[6];
    private readonly long[] _most = new long[6];
    private float _loudness;
    private int _played;
    private int _sinceSkip;

    // how long nothing may have gone wrong before sound is left out
    private long _patience = Shortest;
    private long _missing;
    private long _sinceMissing;
    private bool _skipped;

    /// <summary>Whether sound was waiting all the time that nobody needed.</summary>
    public bool Needed
    {
        get
        {
            if (_sinceMissing < _patience) return false;
            var least = Min(_least);
            // the more uneven packets arrive, the less three good seconds say about the next ones
            var uneven = Math.Max(0, Max(_most) - least - Usual);
            return least >= Reserve + uneven;
        }
    }

    /// <summary>After each time the device got sound.</summary>
    /// <param name="count">What it asked for.</param>
    /// <param name="got">What there was.</param>
    /// <param name="waiting">What is there for the next time.</param>
    /// <param name="tooLate">Whether a packet came after its turn since the last time.</param>
    public void Read(int count, int got, long waiting, bool tooLate)
    {
        Learn(count, got, tooLate);
        _played += count;
        if (_played >= Period)
        {
            _played = 0;
            Array.Copy(_least, 0, _least, 1, _least.Length - 1);
            Array.Copy(_most, 0, _most, 1, _most.Length - 1);
            _least[0] = _most[0] = waiting;
        }

        _least[0] = Math.Min(_least[0], waiting);
        _most[0] = Math.Max(_most[0], waiting);
    }

    /// <summary>
    ///     Some connections have a hiccup every few seconds. There it is better to stay late than to have a hole each time.
    /// </summary>
    private void Learn(int count, int got, bool tooLate)
    {
        if (tooLate) Failed();
        if (got > 0 && _missing > 0)
        {
            if (_missing < NewTransmission) Failed();
            else _patience = Math.Max(Shortest, _patience / 2);
            _skipped = false;
            _missing = 0;
        }

        _sinceMissing += got;
        if (got == count) return;
        _missing += count - got;
        _sinceMissing = 0;
    }

    private void Failed()
    {
        if (_skipped) _patience = Math.Min(Longest, _patience * 4);
        _skipped = false;
        _sinceMissing = 0;
    }

    /// <summary>Leaves out the first 10 ms if they are quiet, by fading them into the next 10.</summary>
    /// <param name="sound">What comes next. It is changed.</param>
    public bool Skip(Span<float> sound)
    {
        // what was faded has to be heard first
        if (_sinceSkip < Block || sound.Length < 2 * Block || !Needed) return false;

        var skipped = sound[..Block];
        var next = sound.Slice(Block, Block);
        var quiet = Math.Max(_loudness * 0.05f, 0.001f);
        if (Loudness(skipped) > quiet || Loudness(next) > quiet) return false;

        for (var i = 0; i < Block; i++)
        {
            var share = (i + 0.5f) / Block;
            next[i] = next[i] * share + skipped[i] * (1 - share);
        }

        for (var i = 0; i < _least.Length; i++)
        {
            _least[i] -= Block;
            _most[i] -= Block;
        }

        _sinceSkip = 0;
        _skipped = true;
        return true;
    }

    public void Played(ReadOnlySpan<float> sound)
    {
        _sinceSkip = Math.Min(_sinceSkip + sound.Length, Block);
        // half as loud after three seconds
        _loudness = Math.Max(Loudness(sound), _loudness * (1 - 0.000005f * sound.Length));
    }

    private static long Min(long[] values)
    {
        var min = values[0];
        foreach (var value in values) min = Math.Min(min, value);
        return min;
    }

    private static long Max(long[] values)
    {
        var max = values[0];
        foreach (var value in values) max = Math.Max(max, value);
        return max;
    }

    private static float Loudness(ReadOnlySpan<float> sound)
    {
        var sum = 0f;
        foreach (var sample in sound) sum += sample * sample;
        return sound.Length == 0 ? 0 : MathF.Sqrt(sum / sound.Length);
    }
}