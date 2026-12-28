using System;
using System.Collections.Generic;
using System.Text;
using NAudio.Wave;

namespace SRS.Audio.Noise;

internal interface INoiseProvider
{
    public int SampleRate { init; }
    public int Read(Span<float> buffer, double carrierFrequency);
    /// <summary>Makes the noise for the next reads.</summary>
    public void Advance(TimeSpan duration);
}