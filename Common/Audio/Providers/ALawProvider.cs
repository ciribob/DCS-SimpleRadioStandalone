using NAudio.Codecs;
using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal class ALawProvider : ISampleProvider
    {
        private ISampleProvider source;
        public WaveFormat WaveFormat => source.WaveFormat;

        public ALawProvider(ISampleProvider source)
        {
            this.source = source;
        }

        public int Read(Span<float> buffer)
        {
            var samplesRead = source.Read(buffer);
            for (int i = 0; i < samplesRead; ++i)
            {
                // A-law works with 13-bit signed integer samples - 2^13 = 8192.
                // This'll introduce some additional 'loss precsion' contributing to the effect..
                buffer[i] = ALawDecoder.ALawToLinearSample(ALawEncoder.LinearToALawSample((short)(buffer[i] * 8192))) / 8192f;
            }

            return samplesRead;
        }
    }
}
