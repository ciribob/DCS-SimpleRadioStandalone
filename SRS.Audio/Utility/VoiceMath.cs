using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;

/// <summary>What happens to a received voice before the radio effects.</summary>
internal static class VoiceMath
{
    /// <summary>
    ///     How much of a transmission is left after losses to range and terrain, from 0 to 1.
    ///     The loss counts twice, which is how weak signals have sounded since 2.3.0.1 (known bug #42).
    /// </summary>
    /// <param name="receivingPower">The fraction of the maximum range the transmission had to cover.</param>
    /// <param name="lineOfSightLoss">0 is no loss.</param>
    public static float VolumeAfterLoss(double receivingPower, float lineOfSightLoss)
    {
        // linear, from 15% down to 0% at the edge of the range
        var volume = receivingPower > 0.85 ? (float)(1.0 - receivingPower) : 1f;
        if (lineOfSightLoss > 0) volume *= 1f - lineOfSightLoss;
        return volume * volume;
    }

    public static void Multiply(Span<float> audio, float volume)
    {
        var vectors = MemoryMarshal.Cast<float, Vector<float>>(audio);
        foreach (ref var vector in vectors) vector *= volume;
        foreach (ref var sample in audio[(vectors.Length * Vector<float>.Count)..]) sample *= volume;
    }

    /// <summary>
    ///     Adds a sound that repeats, leaving out the samples that would clip.
    /// </summary>
    /// <param name="position">Where in the sound to start.</param>
    /// <returns>Where in the sound to continue.</returns>
    public static int MixLoop(Span<float> audio, ReadOnlySpan<float> loop, float volume, int position)
    {
        if (loop.IsEmpty) return 0;
        if (position >= loop.Length) position = 0;

        while (!audio.IsEmpty)
        {
            var count = Math.Min(audio.Length, loop.Length - position);
            Mix(audio[..count], loop.Slice(position, count), volume);
            audio = audio[count..];
            position = position + count == loop.Length ? 0 : position + count;
        }

        return position;
    }

    private static void Mix(Span<float> audio, ReadOnlySpan<float> sound, float volume)
    {
        var audioVectors = MemoryMarshal.Cast<float, Vector<float>>(audio);
        var soundVectors = MemoryMarshal.Cast<float, Vector<float>>(sound);
        for (var i = 0; i < audioVectors.Length; i++)
        {
            var mixed = audioVectors[i] + soundVectors[i] * volume;
            var clips = Vector.GreaterThan(Vector.Abs(mixed), Vector<float>.One);
            audioVectors[i] = Vector.ConditionalSelect(clips, audioVectors[i], mixed);
        }

        for (var i = audioVectors.Length * Vector<float>.Count; i < audio.Length; i++)
        {
            var mixed = audio[i] + sound[i] * volume;
            if (Math.Abs(mixed) <= 1) audio[i] = mixed;
        }
    }
}
