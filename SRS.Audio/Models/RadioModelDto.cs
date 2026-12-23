using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Dsp;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models.Dto;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using NAudio.Utils;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models.Dto;

[JsonConverter(typeof(JsonIFilterConverter))]

internal abstract class IFilter
{
    public required float Frequency { get; set; }
    public abstract Dsp.IFilter ToFilter();
};

internal class FirstOrderLowPassFilter : IFilter
{
    public override Dsp.IFilter ToFilter()
    {
        return FirstOrderFilter.LowPass(Constants.OUTPUT_SAMPLE_RATE, Frequency);
    }
}

internal class FirstOrderHighPassFilter : IFilter
{
    public override Dsp.IFilter ToFilter()
    {
        return FirstOrderFilter.HighPass(Constants.OUTPUT_SAMPLE_RATE, Frequency);
    }
}

internal abstract class IBiQuadFilter : IFilter
{
    public required float Q { get; set; }
}

internal class BiQuadHighPassFilter : IBiQuadFilter
{
    public override Dsp.IFilter ToFilter()
    {
        return new Dsp.BiQuadFilter
        {
            Filter = NAudio.Dsp.BiQuadFilter.HighPassFilter(Constants.OUTPUT_SAMPLE_RATE, Frequency, Q)
        };
    }
};



internal class BiQuadLowPassFilter : IBiQuadFilter
{
    public override Dsp.IFilter ToFilter()
    {
        return new Dsp.BiQuadFilter
        {
            Filter = NAudio.Dsp.BiQuadFilter.LowPassFilter(Constants.OUTPUT_SAMPLE_RATE, Frequency, Q)
        };
    }
};

internal class BiQuadPeakingEQFilter : IBiQuadFilter
{
    public required float Gain { get; set; }

    public override Dsp.IFilter ToFilter()
    {
        return new Dsp.BiQuadFilter
        {
            Filter = NAudio.Dsp.BiQuadFilter.PeakingEQ(Constants.OUTPUT_SAMPLE_RATE, Frequency, Q, Gain)
        };
    }
};

[JsonDerivedType(typeof(ChainEffect), typeDiscriminator: "chain")]
[JsonDerivedType(typeof(FiltersEffect), typeDiscriminator: "filters")]

[JsonDerivedType(typeof(SaturationEffect), typeDiscriminator: "saturation")]
[JsonDerivedType(typeof(CompressorEffect), typeDiscriminator: "compressor")]
[JsonDerivedType(typeof(SidechainCompressorEffect), typeDiscriminator: "sidechainCompressor")]
[JsonDerivedType(typeof(GainEffect), typeDiscriminator: "gain")]

[JsonDerivedType(typeof(CVSDEffect), typeDiscriminator: "cvsd")]
internal abstract class IEffect
{
    public abstract ISampleProvider ToSampleProvider(ISampleProvider source);
};

internal class CVSDEffect : IEffect
{
    public override ISampleProvider ToSampleProvider(ISampleProvider source)
    {
        return new CVSDProvider(source);
    }
};

internal class ChainEffect : IEffect
{
    public required IEffect[] Effects { get; set; }
    public override ISampleProvider ToSampleProvider(ISampleProvider source)
    {
        var last = source;
        foreach (var effect in Effects)
        {
            last = effect.ToSampleProvider(last);
        }
        return last;
    }
};

internal class FiltersEffect : IEffect
{
    public required IFilter[] Filters { get; set; }
    public override ISampleProvider ToSampleProvider(ISampleProvider source)
    {
        var filters = new Dsp.IFilter[Filters.Length];
        for (var i = 0; i < Filters.Length; ++i)
        {
            filters[i] = Filters[i].ToFilter();
        }
        return new FiltersProvider(source)
        {
            Filters = filters
        };
    }
};

internal class SaturationEffect : IEffect
{
    public required float Gain { get; set; }
    public required float Threshold { get; set; }

    public override ISampleProvider ToSampleProvider(ISampleProvider source)
    {
        return new SaturationProvider(source)
        {
            GainDB = Gain,
            ThresholdDB = Threshold
        };
    }
};

internal class CompressorEffect : IEffect
{
    public required float Attack { get; set; }
    public required float MakeUp { get; set; }
    public required float Release { get; set; }
    public required float Threshold { get; set; }
    public required float Ratio { get; set; }

    public override ISampleProvider ToSampleProvider(ISampleProvider source)
    {
        return new SimpleCompressorEffect(source)
        {
            Attack = Attack * 1000,
            MakeUpGain = MakeUp,
            Release = Release * 1000,
            Threshold = Threshold,
            Ratio = Ratio,
            Enabled = true,
        };
    }
};

internal class SidechainCompressorEffect : IEffect
{
    public required float Attack { get; set; }
    public required float MakeUp { get; set; }
    public required float Release { get; set; }
    public required float Threshold { get; set; }
    public required float Ratio { get; set; }
    public required IEffect SidechainEffect {  get; set; }

    public override ISampleProvider ToSampleProvider(ISampleProvider source)
    {
        return new SidechainCompressorProvider
        {
            Compressor = new Dsp.SidechainCompressor(Attack * 1000, Release * 1000, source.WaveFormat.SampleRate)
            {
                MakeUpGain = MakeUp,
                Threshold = Threshold,
                Ratio = Ratio,
            },
            SignalProvider = source,
            SidechainProvider = SidechainEffect.ToSampleProvider(new NoopSampleProvider()
            {
                WaveFormat = source.WaveFormat
            })
        };
    }
}

internal class GainEffect : IEffect
{
    public required float Gain {  get; set; }

    public override ISampleProvider ToSampleProvider(ISampleProvider source)
    {
        return new VolumeSampleProvider(source)
        {
            Volume = (float)Decibels.DecibelsToLinear(Gain),
        };
    }
};

internal class RadioModel
{
    public required int Version { get; set; }
    public required float NoiseGain { get; set; }
    public required IEffect TxEffect { get; set; }
    public required IEffect RxEffect { get; set; }
    public IEffect EncryptionEffect { get; set; }

};
