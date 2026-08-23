using NAudio.Effects;
using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal class FiltersProvider : AudioEffect
    {
        public Dsp.IFilter[] Filters { get; set; }

        protected override void OnConfigure(WaveFormat format)
        {
            
        }

        protected override void ProcessBlock(Span<float> buffer)
        {
            foreach (var filter in Filters)
            {
                for (int i = 0; i < buffer.Length; ++i)
                {
                    // ignore perfect silence.
                    if (buffer[i] != 0)
                    {
                        buffer[i] = filter.Transform(buffer[i]);
                    }
                    
                }
            }
        }
    }
}
