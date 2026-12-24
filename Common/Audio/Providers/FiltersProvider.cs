using NAudio.Effects;
using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal class FiltersProvider : AudioEffect
    {
        public Dsp.IFilter[] Filters { get; set; }

        protected override void OnConfigure(WaveFormat format)
        {
            //  Reset(?)
        }

        protected override void ProcessBlock(Span<float> buffer)
        {
            foreach (var filter in Filters)
            {
                filter.Transform(buffer, buffer);
            }
        }
    }
}
