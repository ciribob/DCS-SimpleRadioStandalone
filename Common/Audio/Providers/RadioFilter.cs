using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using NAudio.Effects;
using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

public class RadioFilter : ISampleProvider
{
    public const float CLIPPING_MAX = 4000 / 32768f;
    public const float CLIPPING_MIN = -CLIPPING_MAX;

    private EffectSampleProvider Arc210 { get; init; }

    public RadioFilter(ISampleProvider sampleProvider)
    {
        Arc210 = new(sampleProvider, DefaultRadioModels.BuildArc210().TxEffect.ToAudioEffect());
    }

    public WaveFormat WaveFormat => Arc210.WaveFormat;

    public int Read(Span<float> buffer)
    {
        return Arc210.Read(buffer);
    }
}