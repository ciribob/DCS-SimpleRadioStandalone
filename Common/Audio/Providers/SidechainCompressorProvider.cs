using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Dsp;
using NAudio.Effects;
using NAudio.Wave;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal class SidechainCompressorProvider : AudioEffect
    {
        public SidechainCompressor Compressor { get; set; }
        public IAudioEffect SidechainProvider { get; set; }

        protected override void OnConfigure(WaveFormat format)
        {
            Compressor.SampleRate = format.SampleRate;
            SidechainProvider.Configure(format);
        }

        protected override void ProcessBlock(Span<float> buffer)
        {
            var floatPool = ArrayPool<float>.Shared;

            var sidechainBuffer = floatPool.Rent(buffer.Length);
            buffer.Slice(0, buffer.Length).CopyTo(sidechainBuffer.AsSpan(0, buffer.Length));
            SidechainProvider.Process(sidechainBuffer.AsSpan(0, buffer.Length));

            for (var i = 0; i < buffer.Length; ++i)
            {
                buffer[i] = (float)Compressor.Process(sidechainBuffer[i], buffer[i]);
            }

            floatPool.Return(sidechainBuffer);
        }

        public override void Reset()
        {
            SidechainProvider.Reset();
            base.Reset();
        }
    }
}
