using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace SRS.Audio.Dsp;

/// <summary>What happens to a received voice before the radio effects.</summary>
internal static class VoiceMath
{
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
