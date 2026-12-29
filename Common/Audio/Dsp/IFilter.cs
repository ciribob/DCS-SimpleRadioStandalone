using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Dsp
{
    internal interface IFilter
    {
        public float Transform(float input);
        public void Transform(ReadOnlySpan<float> source, Span<float> destination);
    }
}
