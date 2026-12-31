using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal class CachedEffectProvider : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1);

        public int Read(Span<float> buffer)
        {
            var processed = 0;
            do
            {
                var availableSamples = Effect.AudioEffectFloat.Length - Position;
                var samplesToCopy = Math.Min(availableSamples, buffer.Length - processed);
                Effect.AudioEffectFloat.AsSpan(Position, samplesToCopy).CopyTo(buffer.Slice(processed));
                Position += samplesToCopy;

                if (Position == Effect.AudioEffectFloat.Length)
                {
                    Position = PositionRollover(Position, Effect.AudioEffectFloat.Length);
                }

                processed += samplesToCopy;
            } while (processed < buffer.Length);

            return processed;
        }

        public bool Enabled { get; set; } = true;
        public bool Active => Enabled && Effect.Loaded;

        public void Seek(int sampleOffset)
        {
            var length = Effect?.AudioEffectFloat?.Length ?? 0;
            Position = length > 0 ? ((sampleOffset % length) + length) % length : 0;
        }

        private int Position { get; set; } = 0;


        public CachedAudioEffect Effect { get; init; }

        protected virtual int PositionRollover(int position, int toneLength)
        {
            if (position == toneLength)
            {
                position = 0;
            }

            return position;
        }
    }
}
