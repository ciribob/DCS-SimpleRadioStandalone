using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

/// <summary>Makes a sound swell each time a rotor blade passes.</summary>
internal sealed class RotorBeatProvider(ISampleProvider source, CockpitSoundModel.RotorBeat beat) : ISampleProvider
{
    private double _bladeProgress; // 0 to 1, from one blade to the next

    public WaveFormat WaveFormat => source.WaveFormat;

    public int Read(Span<float> buffer)
    {
        var count = source.Read(buffer);
        var loudness = beat.Loudness;
        var step = (double)beat.BladesPerSecond / WaveFormat.SampleRate;
        for (var i = 0; i < count; i++)
        {
            var position = (float)_bladeProgress * loudness.Length;
            var index = (int)position % loudness.Length;
            buffer[i] *= float.Lerp(loudness[index], loudness[(index + 1) % loudness.Length], position - (int)position);
            _bladeProgress = (_bladeProgress + step) % 1.0;
        }

        return count;
    }
}
