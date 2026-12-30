using System;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Cockpit;

/// <summary>Makes a sound swell each time a rotor blade passes.</summary>
internal sealed class RotorBeatProvider(ISampleProvider source, CockpitSoundModel.RotorBeat beat) : ISampleProvider
{
    private double _progress; // from one blade to the next is 0 to 1

    public WaveFormat WaveFormat => source.WaveFormat;

    public int Read(Span<float> buffer)
    {
        var count = source.Read(buffer);
        var loudness = beat.Loudness;
        var step = (double)beat.Rate / WaveFormat.SampleRate;
        for (var i = 0; i < count; i++)
        {
            var position = (float)_progress * loudness.Length;
            var index = (int)position % loudness.Length;
            buffer[i] *= float.Lerp(loudness[index], loudness[(index + 1) % loudness.Length], position - (int)position);
            _progress = (_progress + step) % 1.0;
        }

        return count;
    }
}
