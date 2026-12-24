using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using NAudio.Effects;
using NAudio.Utils;
using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Numerics.Tensors;
using System.Text;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Effects
{
    /// <summary>
    /// Runs the signal through a preprocessing effect (ie filtering),
    /// Then runs through the compressor.
    /// Apply the gain reduction/make up to the original signal.
    /// </summary>
    internal sealed class SidechainCompressorEffect : AudioEffect
    {
        public CompressorEffect Compressor { get; init; }
        public IAudioEffect Sidechain { get; init; }
        protected override void OnConfigure(WaveFormat format)
        {
            Compressor.Configure(format);
            Sidechain.Configure(format);
        }

        protected override void ProcessBlock(Span<float> buffer)
        {
            using var sidechainBuffer = new PooledArray<float>(buffer.Length);
            buffer.CopyTo(sidechainBuffer.Span);
            Sidechain.Process(sidechainBuffer.Span);
            Compressor.Process(sidechainBuffer.Span);

            var makeUp = Decibels.DecibelsToLinear(Compressor.MakeUpGainDb);
            var reduction = Decibels.DecibelsToLinear(-Compressor.GainReductionDb);
            var gain = reduction * makeUp;

            TensorPrimitives.Multiply(buffer, (float)gain, buffer);

        }

        public override void Reset()
        {
            Compressor.Reset();
            Sidechain.Reset();
            base.Reset();
        }
    }
}
