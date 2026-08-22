using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Codecs;
using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal class CVSDProvider : ISampleProvider
    {
        private ISampleProvider source;
        private CVSD cvsd = new CVSD();

        public WaveFormat WaveFormat => source.WaveFormat;

        public CVSDProvider(ISampleProvider source)
        {
            this.source = source;
        }

        public int Read(Span<float> buffer)
        {
            var samplesRead = source.Read(buffer);
            for (int i = 0; i < samplesRead; ++i)
            {
                buffer[i] = cvsd.Transform(buffer[i]);
            }

            return samplesRead;
        }
    }
}
