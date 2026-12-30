using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;

/// <summary>
/// The recipe for the sound of a cockpit: noise and whistles, and for helicopters the beat of the rotor.
/// See AudioEffects/Ambient/HOWTO.md. Levels are in dB, where 0 dB is the loudness of the whole sound.
/// </summary>
public sealed class CockpitSoundModel
{
    private const float MaximumLevel = 20f; // dB. More can only be a mistake

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>The noise in each of the <see cref="ThirdOctaves"/>.</summary>
    public required float[] Noise { get; init; }

    public Tone[] Tones { get; init; } = [];

    /// <summary>Only for helicopters.</summary>
    public RotorBeat Rotor { get; init; }

    public static CockpitSoundModel FromJson(string json)
    {
        var model = JsonSerializer.Deserialize<CockpitSoundModel>(json, JsonOptions);
        model.Validate();
        return model;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>The sound itself. It never ends and never repeats, and its loudness is 1 (RMS).</summary>
    public ISampleProvider ToSampleProvider(int sampleRate)
    {
        ISampleProvider noise = new ShapedNoiseProvider(Noise, sampleRate);
        if (Rotor != null) noise = new RotorBeatProvider(noise, Rotor);

        var tones = Tones.Select(tone => new SignalGenerator(sampleRate, 1)
        {
            Type = SignalGeneratorType.Sin,
            Frequency = tone.Frequency,
            Gain = Math.Sqrt(2) * Math.Pow(10, tone.Level / 20), // the peak of a sine is that much above its RMS
        });

        return new MixingSampleProvider(tones.Prepend(noise));
    }

    private void Validate()
    {
        Require(Noise?.Length == ThirdOctaves.Count && Noise.All(IsLevel), $"noise needs {ThirdOctaves.Count} levels");
        Require(Tones != null && Tones.All(tone => tone is { Frequency: > 0 and < 20000 } && IsLevel(tone.Level)),
            "each tone needs a frequency and a level");
        Require(Rotor == null || Rotor.BladesPerSecond is > 0 and < 1000, "the rotor needs blades per second");
        Require(Rotor == null || (Rotor.Loudness?.Length > 1 && Rotor.Loudness.All(value => value is >= 0 and < 100)),
            "the rotor needs the loudness while a blade passes");
    }

    private static bool IsLevel(float level) => float.IsFinite(level) && level <= MaximumLevel;

    private static void Require(bool isRight, string message)
    {
        if (!isRight) throw new InvalidDataException(message);
    }

    /// <summary>A whistle.</summary>
    /// <param name="Frequency">In Hz.</param>
    /// <param name="Level">In dB.</param>
    public sealed record Tone(float Frequency, float Level);

    /// <param name="Loudness">How the noise swells while one passes, in equal steps. 1 is the average.</param>
    public sealed record RotorBeat(float BladesPerSecond, float[] Loudness);
}
