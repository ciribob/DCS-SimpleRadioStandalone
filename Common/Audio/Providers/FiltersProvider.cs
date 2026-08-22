using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal class FiltersProvider : ISampleProvider
    {
        public Dsp.IFilter[] Filters { get; set; }
        ISampleProvider Source;

        public FiltersProvider(ISampleProvider source)
        {
            Source = source;
        }

        public WaveFormat WaveFormat => Source.WaveFormat;

        public int Read(Span<float> buffer)
        {
            var samplesRead = Source.Read(buffer);
            foreach (var filter in Filters)
            {
                for (int i = 0; i < samplesRead; ++i)
                {
                    // ignore perfect silence.
                    if (buffer[i] != 0)
                    {
                        buffer[i] = filter.Transform(buffer[i]);
                    }
                    
                }
            }

            return samplesRead;
        }
    }
}
