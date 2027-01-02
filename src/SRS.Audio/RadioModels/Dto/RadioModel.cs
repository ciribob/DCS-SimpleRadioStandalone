using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using SRS.Audio.Dsp;
using SRS.Audio.Effects;
using SRS.Protocol;

namespace SRS.Audio.RadioModels.Dto;

[JsonConverter(typeof(JsonIFilterConverter))]

internal abstract class IFilter
{
    public required int Frequency { get; set; }
    public abstract Dsp.IFilter ToFilter();
}

internal sealed class FirstOrderLowPassFilter : IFilter
{
    public override Dsp.IFilter ToFilter()
    {
        return FirstOrderFilter.LowPass(Constants.OUTPUT_SAMPLE_RATE, Frequency);
    }
}

internal sealed class FirstOrderHighPassFilter : IFilter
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

internal sealed class BiQuadHighPassFilter : IBiQuadFilter
{
    public override Dsp.IFilter ToFilter()
    {
        return new Dsp.BiQuadFilter
        {
            Filter = NAudio.Dsp.BiQuadFilter.HighPassFilter(Constants.OUTPUT_SAMPLE_RATE, Frequency, Q)
        };
    }
}

internal sealed class BiQuadLowPassFilter : IBiQuadFilter
{
    public override Dsp.IFilter ToFilter()
    {
        return new Dsp.BiQuadFilter
        {
            Filter = NAudio.Dsp.BiQuadFilter.LowPassFilter(Constants.OUTPUT_SAMPLE_RATE, Frequency, Q)
        };
    }
}

internal sealed class BiQuadPeakingEQFilter : IBiQuadFilter
{
    public required float Gain { get; set; }

    public override Dsp.IFilter ToFilter()
    {
        return new Dsp.BiQuadFilter
        {
            Filter = NAudio.Dsp.BiQuadFilter.PeakingEQ(Constants.OUTPUT_SAMPLE_RATE, Frequency, Q, Gain)
        };
    }
}

internal abstract class BiQuadNOrderFilter : IFilter
{
    public required int Order { get; set; }
}

internal sealed class BiQuadNOrderLowPassFilter : BiQuadNOrderFilter
{
    public override Dsp.IFilter ToFilter()
    {
        return Dsp.BiQuadNOrderFilter.LowPass(Constants.OUTPUT_SAMPLE_RATE, Order, Frequency);
    }
}

internal sealed class BiQuadNOrderHighPassFilter : BiQuadNOrderFilter
{
    public override Dsp.IFilter ToFilter()
    {
        return Dsp.BiQuadNOrderFilter.HighPass(Constants.OUTPUT_SAMPLE_RATE, Order, Frequency);
    }
}

[JsonDerivedType(typeof(ChainEffect), typeDiscriminator: "chain")]
[JsonDerivedType(typeof(FiltersEffect), typeDiscriminator: "filters")]

[JsonDerivedType(typeof(SaturationEffect), typeDiscriminator: "saturation")]
[JsonDerivedType(typeof(CompressorEffect), typeDiscriminator: "compressor")]
[JsonDerivedType(typeof(SidechainCompressorEffect), typeDiscriminator: "sidechainCompressor")]
[JsonDerivedType(typeof(GainEffect), typeDiscriminator: "gain")]
[JsonDerivedType(typeof(EqualizerEffect), typeDiscriminator: "equalizer")]

[JsonDerivedType(typeof(CVSDEffect), typeDiscriminator: "cvsd")]
internal abstract class IEffect
{
    public abstract NAudio.Effects.IAudioEffect ToAudioEffect();
}

internal sealed class CVSDEffect : IEffect
{
    public override NAudio.Effects.IAudioEffect ToAudioEffect()
    {
        return new CVSDProvider();
    }
}

internal sealed class ChainEffect : IEffect
{
    public required IEffect[] Effects { get; set; }
    public override NAudio.Effects.IAudioEffect ToAudioEffect()
    {
        NAudio.Effects.IAudioEffect[] effects = new NAudio.Effects.IAudioEffect[Effects.Length];
        for (var i = 0; i < Effects.Length; ++i)
        {
            effects[i] = Effects[i].ToAudioEffect();
        }

        return new EffectChain()
        {
            Effects = effects
        };
    }
}

internal sealed class FiltersEffect : IEffect
{
    public required IFilter[] Filters { get; set; }
    public override NAudio.Effects.IAudioEffect ToAudioEffect()
    {
        var filters = new Dsp.IFilter[Filters.Length];
        for (var i = 0; i < Filters.Length; ++i)
        {
            filters[i] = Filters[i].ToFilter();
        }
        return new FiltersProvider()
        {
            Filters = filters
        };
    }
}

internal sealed class SaturationEffect : IEffect
{
    public required float Gain { get; set; }
    public required float Threshold { get; set; }
    public float? OutputGain { get; set; }

    public override NAudio.Effects.IAudioEffect ToAudioEffect()
    {
        // Fold the threshold into the drive: tanh(x * 10^((Gain - Threshold)/20)).
        // Threshold is negative dBFS, so subtracting it raises drive as the
        // saturation knee moves down.
        var driveDb = Gain - Threshold;
        return new NAudio.Effects.SaturationEffect()
        {
            DriveDb = driveDb,
            OutputGainDb = OutputGain ?? -driveDb
        };
    }
}

internal static class CompressorRatioHelper
{
    public static float Normalize(float value)
    {
        // DCS exposes a compressor slope (output dB per input dB above threshold).
        // A slope in (0, 1] is equivalent to a ratio of 1 / slope.
        if (value <= 0f) return 1f;
        if (value <= 1f) return 1f / value;
        return value;
    }
}

internal sealed class CompressorEffect : IEffect
{
    public required float Attack { get; set; }
    public required float MakeUp { get; set; }
    public required float Release { get; set; }
    public required float Threshold { get; set; }
    public required float Ratio { get; set; }

    public override NAudio.Effects.IAudioEffect ToAudioEffect()
    {
        return new NAudio.Effects.CompressorEffect()
        {
            AttackMs = (float)TimeSpan.FromSeconds(Attack).TotalMilliseconds,
            MakeUpGainDb = MakeUp,
            ReleaseMs = (float)TimeSpan.FromSeconds(Release).TotalMilliseconds,
            ThresholdDb = Threshold,
            Ratio = CompressorRatioHelper.Normalize(Ratio),
        };
    }
}

internal sealed class SidechainCompressorEffect : IEffect
{
    public required float Attack { get; set; }
    public required float MakeUp { get; set; }
    public required float Release { get; set; }
    public required float Threshold { get; set; }
    public required float Ratio { get; set; }
    public required IEffect SidechainEffect {  get; set; }

    public override NAudio.Effects.IAudioEffect ToAudioEffect()
    {
        return new Effects.SidechainCompressorEffect
        {
            Compressor = new NAudio.Effects.CompressorEffect
            {
                AttackMs = (float)TimeSpan.FromSeconds(Attack).TotalMilliseconds,
                MakeUpGainDb = MakeUp,
                ReleaseMs = (float)TimeSpan.FromSeconds(Release).TotalMilliseconds,
                ThresholdDb = Threshold,
                Ratio = CompressorRatioHelper.Normalize(Ratio),
            },
            Sidechain = SidechainEffect.ToAudioEffect()
        };
    }
}

internal sealed class GainEffect : IEffect
{
    public required float Gain {  get; set; }

    public override NAudio.Effects.IAudioEffect ToAudioEffect()
    {
        return new NAudio.Effects.GainEffect()
        {
            GainDb = Gain,
        };
    }
}

internal sealed class EqualizerBand
{
    public string Type { get; set; } = "peaking";
    public float Frequency { get; set; }
    public float Q { get; set; } = 0.707f;
    public float GainDb { get; set; }
    public float ShelfSlope { get; set; } = 1f;
}

internal sealed class EqualizerEffect : IEffect
{
    public required EqualizerBand[] Bands { get; set; }

    public override NAudio.Effects.IAudioEffect ToAudioEffect()
    {
        var bands = new NAudio.Effects.EqualizerBand[Bands.Length];
        for (var i = 0; i < Bands.Length; i++)
        {
            var band = Bands[i];
            if (!Enum.TryParse<NAudio.Effects.EqualizerBandType>(band.Type, true, out var type))
                throw new JsonException($"Unsupported equalizer band type \"{band.Type}\".");

            bands[i] = new NAudio.Effects.EqualizerBand
            {
                Type = type,
                Frequency = band.Frequency,
                Q = band.Q > 0f ? band.Q : 0.707f,
                GainDb = band.GainDb,
                ShelfSlope = band.ShelfSlope
            };
        }

        return new NAudio.Effects.Equalizer(bands);
    }
}

internal class RadioModel
{
    public required int Version { get; set; }

    /// <summary>Only in files of version 1, and no longer used.</summary>
    public float NoiseGain { get; set; }

    public required IEffect TxEffect { get; set; }
    public required IEffect RxEffect { get; set; }
    public IEffect EncryptionEffect { get; set; }

    /// <summary>The weakest signal it receives.</summary>
    public double? RxSensitivityDbm { get; set; }

    /// <summary>Its own noise, as if it came from the antenna.</summary>
    public double? RxNoiseFloorDbm { get; set; }
}
