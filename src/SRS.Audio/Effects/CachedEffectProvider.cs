using System;
using NAudio.Wave;
using SRS.Protocol;

namespace SRS.Audio.Effects;

internal class CachedEffectProvider : ISampleProvider
{
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1);

    public int Read(float[] buffer, int offset, int count)
    {
        var processed = 0;
        do
        {
            var availableSamples = _effect.AudioEffectFloat.Length - Position;
            var samplesToCopy = Math.Min(availableSamples, count - processed);
            Array.Copy(_effect.AudioEffectFloat, Position, buffer, offset + processed, samplesToCopy);
            Position += samplesToCopy;

            if (Position == _effect.AudioEffectFloat.Length)
            {
                Position = PositionRollover(Position, _effect.AudioEffectFloat.Length);
            }

            processed += samplesToCopy;
        } while (processed < count);

        return processed;
    }

    public bool Enabled { get; set; } = true;

    /// <summary>Without any sound in the file there is nothing to repeat: reading would never end.</summary>
    public bool Active => Enabled && _effect is { Loaded: true, AudioEffectFloat.Length: > 0 };


    private int Position { get; set; } = 0;


    private readonly CachedAudioEffect _effect;

    public CachedEffectProvider(CachedAudioEffect Effect)
    {
        _effect = Effect;
    }

    protected virtual int PositionRollover(int position, int toneLength)
    {
        if (position == toneLength)
        {
            position = 0;
        }

        return position;
    }
}
