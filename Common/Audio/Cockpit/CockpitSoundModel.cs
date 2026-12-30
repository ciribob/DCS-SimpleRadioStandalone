using System;
using System.IO;
using System.Text.Json;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Cockpit;

/// <summary>
/// What a cockpit sounds like at any engine speed, airspeed and door position. Comes from a .json file next to the
/// recording of that cockpit, see AudioEffects/Ambient/HOWTO.md.
/// Levels are in dB, where 0 dB is as loud as the recording: the cockpit at cruise, with the canopy closed.
/// </summary>
public sealed class CockpitSoundModel
{
    public const int CurrentVersion = 1;

    /// <summary>The middle of the noise bands: a third of an octave each, from 25 Hz to 16 kHz.</summary>
    public static readonly float[] BandFrequencies = BuildBandFrequencies();

    public required int Version { get; init; }

    /// <summary>The noise of the engine at different speeds, slowest first.</summary>
    public required EngineLevel[] Engine { get; init; }

    /// <summary>The noise of the air flowing past, if there is any.</summary>
    public AirNoise Air { get; init; }

    /// <summary>How much louder each band is with the canopy or door open.</summary>
    public float[] Open { get; init; }

    public Tone[] Tones { get; init; } = [];

    /// <summary>For helicopters.</summary>
    public RotorBeat Rotor { get; init; }

    public static CockpitSoundModel Load(string path)
    {
        using var stream = File.OpenRead(path);
        var model = JsonSerializer.Deserialize<CockpitSoundModel>(stream, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
        });

        return model.IsValid() ? model : throw new InvalidDataException($"{path} is not a complete cockpit sound");
    }

    private bool IsValid()
    {
        return Version == CurrentVersion
               && Engine is { Length: > 0 }
               && Array.TrueForAll(Engine, level => level.Noise?.Length == BandFrequencies.Length)
               && (Air == null || (Air.Speed > 0 && Air.Noise?.Length == BandFrequencies.Length))
               && (Open == null || Open.Length == BandFrequencies.Length)
               && Tones != null
               && (Rotor == null || Rotor.IsValid());
    }

    private static float[] BuildBandFrequencies()
    {
        var bands = new float[29];
        for (var i = 0; i < bands.Length; i++) bands[i] = 1000f * MathF.Pow(2f, (i - 16) / 3f);

        return bands;
    }

    public sealed class EngineLevel
    {
        /// <summary>In percent.</summary>
        public required float Rpm { get; init; }

        /// <summary>For each of the <see cref="BandFrequencies"/>.</summary>
        public required float[] Noise { get; init; }

        /// <summary>The pitch of the tones that follow the engine, compared with the frequency they are listed with.</summary>
        public float Pitch { get; init; } = 1f;

        /// <summary>How much louder those tones are than they are listed with.</summary>
        public float Tones { get; init; }
    }

    public sealed class AirNoise
    {
        /// <summary>The indicated airspeed these levels were measured at, in knots.</summary>
        public required float Speed { get; init; }

        public required float[] Noise { get; init; }
    }

    public sealed class Tone
    {
        /// <summary>In Hz.</summary>
        public required float Frequency { get; init; }

        public required float Level { get; init; }

        /// <summary>The level with the canopy or door open, if that makes a difference.</summary>
        public float? OpenLevel { get; init; }

        /// <summary>In Hz: 0 is a steady whistle, more makes it waver.</summary>
        public float Width { get; init; }

        /// <summary>Whether it is the whine of the engine. Otherwise it is equipment, and always the same.</summary>
        public bool FollowsEngine { get; init; }
    }

    public sealed class RotorBeat
    {
        /// <summary>Between the ranges of <see cref="Loudness"/>, in Hz.</summary>
        public static readonly float[] Splits = [150f, 600f, 2500f];

        /// <summary>How many blades pass in a second.</summary>
        public required float Rate { get; init; }

        /// <summary>The loudness of the noise while one blade passes, for low to high noise. Its mean square is 1.</summary>
        public required float[][] Loudness { get; init; }

        internal bool IsValid()
        {
            return Rate > 0 && Loudness?.Length == Splits.Length + 1
                            && Array.TrueForAll(Loudness, range => range is { Length: > 1 });
        }
    }
}
