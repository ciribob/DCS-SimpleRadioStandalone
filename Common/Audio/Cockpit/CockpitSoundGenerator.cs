using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Cockpit;

/// <summary>
/// Makes the sound of a cockpit from an <see cref="CockpitSoundModel"/>: noise, whistles, and for helicopters the beat of
/// the rotor. It follows the engine, the airspeed and the door, and never repeats.
/// </summary>
public sealed class CockpitSoundGenerator
{
    // The state arrives in coarse steps. Gliding between them hides that.
    private const float GlideSeconds = 0.6f;

    private readonly CockpitSoundModel _model;
    private readonly int _sampleRate;
    private readonly ShapedNoise[] _noises;
    private readonly WaveringTone[] _tones;

    private readonly float[] _amplitudes = new float[ShapedNoise.BinCount];
    private readonly float[] _noiseBlock = new float[ShapedNoise.BlockSize];
    private readonly float[] _block = new float[ShapedNoise.BlockSize];
    private int _position = ShapedNoise.BlockSize; // all of the block is used up

    private CockpitState? _state;
    private float _rotorPhase; // from one blade to the next is 0 to 1

    public CockpitSoundGenerator(CockpitSoundModel model, int sampleRate, int? seed = null)
    {
        _model = model;
        _sampleRate = sampleRate;
        var random = seed == null ? new Random() : new Random(seed.Value);

        // The rotor changes the loudness of low and high noise differently, so there is one for each range.
        var splits = model.Rotor == null ? [] : CockpitSoundModel.RotorBeat.Splits;
        _noises = new ShapedNoise[splits.Length + 1];
        for (var i = 0; i < _noises.Length; i++)
        {
            var first = i == 0 ? 0 : BinOf(splits[i - 1]);
            var end = i == splits.Length ? ShapedNoise.BinCount : BinOf(splits[i]);
            _noises[i] = new ShapedNoise(first, end, random);
        }

        _tones = Array.ConvertAll(model.Tones, tone => new WaveringTone(tone.Width, sampleRate, random));
    }

    private float BinWidth => _sampleRate / 2f / ShapedNoise.BinCount;

    /// <summary>Fills the buffer. Its average loudness is 1 (RMS) at cruise.</summary>
    public void Read(Span<float> buffer, CockpitState state)
    {
        while (!buffer.IsEmpty)
        {
            if (_position == _block.Length) MakeBlock(state);

            var count = Math.Min(buffer.Length, _block.Length - _position);
            _block.AsSpan(_position, count).CopyTo(buffer);
            _position += count;
            buffer = buffer[count..];
        }
    }

    private void MakeBlock(CockpitState target)
    {
        var blockSeconds = (float)_block.Length / _sampleRate;
        var state = _state?.GlideTo(target, 1f - MathF.Exp(-blockSeconds / GlideSeconds)) ?? target;
        _state = state;
        var engine = EngineAt(state.Rpm);

        Array.Clear(_block);
        ShapeNoise(state);
        AddNoise(engine.RotorSpeed);
        AddTones(engine, state.Open);
        _position = 0;
    }

    private void ShapeNoise(CockpitState state)
    {
        var bands = CockpitSoundModel.BandFrequencies;
        Span<float> densities = stackalloc float[bands.Length]; // dB in each Hz
        for (var band = 0; band < bands.Length; band++)
        {
            var bandWidth = bands[band] * 0.2316f; // a third of an octave
            densities[band] = 10f * MathF.Log10(NoisePower(band, state) / bandWidth);
        }

        for (var bin = 1; bin < _amplitudes.Length; bin++)
        {
            var band = 3f * MathF.Log2(bin * BinWidth / bands[0]);
            var density = Interpolate(densities, band);
            _amplitudes[bin] = MathF.Sqrt(ToPower(density) * BinWidth);
        }
    }

    private float NoisePower(int band, CockpitState state)
    {
        var power = ToPower(EngineNoise(band, state.Rpm));
        if (_model.Air != null && state.Speed > 0f)
        {
            // The pressure of the air grows with the square of the speed. In the cockpit it is heard as half of that.
            var speed = state.Speed / _model.Air.Speed;
            power += ToPower(_model.Air.Noise[band]) * speed * speed;
        }

        return power * ToPower(state.Open * (_model.Open?[band] ?? 0f));
    }

    private void AddNoise(float rotorSpeed)
    {
        var rotorStep = _model.Rotor == null ? 0f : _model.Rotor.Rate * rotorSpeed / _sampleRate;
        for (var range = 0; range < _noises.Length; range++)
        {
            _noises[range].Read(_amplitudes, _noiseBlock);
            for (var i = 0; i < _block.Length; i++)
            {
                var loudness = _model.Rotor == null
                    ? 1f
                    : AroundTheClock(_model.Rotor.Loudness[range], _rotorPhase + i * rotorStep);
                _block[i] += _noiseBlock[i] * loudness;
            }
        }

        _rotorPhase = (_rotorPhase + _block.Length * rotorStep) % 1f;
    }

    private void AddTones(EngineSetting engine, float open)
    {
        for (var i = 0; i < _tones.Length; i++)
        {
            var tone = _model.Tones[i];
            var level = float.Lerp(tone.Level, tone.OpenLevel ?? tone.Level, open);
            var (pitch, change) = tone.FollowsEngine ? (engine.Pitch, engine.Tones) : (1f, 0f);
            _tones[i].AddTo(_block, tone.Frequency * pitch, MathF.Sqrt(ToPower(level + change)));
        }
    }

    private float EngineNoise(int band, float rpm)
    {
        var (lower, upper, amount) = EngineAround(rpm);
        return float.Lerp(lower.Noise[band], upper.Noise[band], amount) + BelowSlowest(rpm);
    }

    private EngineSetting EngineAt(float rpm)
    {
        var (lower, upper, amount) = EngineAround(rpm);
        return new EngineSetting(
            float.Lerp(lower.Pitch, upper.Pitch, amount) * Math.Min(1f, rpm / _model.Engine[0].Rpm),
            float.Lerp(lower.Tones, upper.Tones, amount) + BelowSlowest(rpm),
            rpm / _model.Engine[^1].Rpm);
    }

    private (CockpitSoundModel.EngineLevel Lower, CockpitSoundModel.EngineLevel Upper, float Amount) EngineAround(float rpm)
    {
        var levels = _model.Engine;
        var next = Array.FindIndex(levels, level => level.Rpm > rpm);
        if (next == 0) return (levels[0], levels[0], 0f);
        if (next < 0) return (levels[^1], levels[^1], 0f);

        var (lower, upper) = (levels[next - 1], levels[next]);
        return (lower, upper, (rpm - lower.Rpm) / (upper.Rpm - lower.Rpm));
    }

    /// <summary>An engine that starts or stops: 12 dB less for each halving of the speed.</summary>
    private float BelowSlowest(float rpm)
    {
        var slowest = _model.Engine[0].Rpm;
        return rpm >= slowest ? 0f : 40f * MathF.Log10(Math.Max(rpm, 1f) / slowest);
    }

    private int BinOf(float frequency) => (int)MathF.Round(frequency / BinWidth);

    private static float ToPower(float decibels) => MathF.Pow(10f, decibels / 10f);

    private static float Interpolate(ReadOnlySpan<float> values, float position)
    {
        position = Math.Clamp(position, 0f, values.Length - 1);
        var index = Math.Min((int)position, values.Length - 2);
        return float.Lerp(values[index], values[index + 1], position - index);
    }

    private static float AroundTheClock(float[] values, float phase)
    {
        var position = (phase - MathF.Floor(phase)) * values.Length;
        var index = (int)position % values.Length;
        return float.Lerp(values[index], values[(index + 1) % values.Length], position - MathF.Floor(position));
    }

    private readonly record struct EngineSetting(float Pitch, float Tones, float RotorSpeed);
}
