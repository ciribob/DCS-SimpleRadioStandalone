using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Text;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    public interface INoiseProvider
    {
        public int SampleRate { init; }
        public int Read(Span<float> buffer, double carrierFrequency);
        public void Advance(TimeSpan duration);
    }
}
