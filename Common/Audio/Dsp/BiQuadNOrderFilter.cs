using NAudio.Dsp;
using System;
using System.Collections.Generic;
using System.Text;


namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Dsp
{
    // N-order filter with numerical stability in min
    // https://altimeter.info/dsp/biquad/
    // https://github.com/igorinov/biquad
    public class BiQuadNOrderFilter : IFilter
    {
        private NAudio.Dsp.BiQuadFilter[] _filters;
        private BiQuadNOrderFilter(int order)
        {
            _filters = new NAudio.Dsp.BiQuadFilter[order / 2];
        }

        public float Transform(float sample)
        {
            foreach (var stage in _filters)
            {
                sample = stage.Transform(sample);
            }

            return sample;
        }

        public void Transform(ReadOnlySpan<float> source, Span<float> destination)
        {
            _filters[0].Transform(source, destination);
            for (var i = 1; i < _filters.Length; ++i)
            {
                _filters[i].Transform(destination, destination);
            }
        }

        public static BiQuadNOrderFilter LowPass(int sampleRate, int order, float cutoffFrequency)
        {
            var filter = new BiQuadNOrderFilter(order);

            var sections = filter._filters.Length;
            for (int i = 0; i < sections; ++i)
            {
                var k = sections - i - 1;
                var phi = Math.PI / (4 * sections) * (k * 2 + 1);

                // var alpha = Math.Sin(w0) / (2 * q) == sin_w0 * Math.Cos(phi)
                // 1 / (2 * q) = Math.Cos(phi)
                // 1 == Math.Cos(phi) * (2 * q)
                // 1 / (2 * Math.Cos(phi)) == q
                var q = 1 / (2 * Math.Cos(phi));
                filter._filters[i] = NAudio.Dsp.BiQuadFilter.LowPassFilter(sampleRate, cutoffFrequency, (float)q);
            }

            return filter;
        }

        public static BiQuadNOrderFilter HighPass(int sampleRate, int order, float cutoffFrequency)
        {
            var filter = new BiQuadNOrderFilter(order);

            var sections = filter._filters.Length;
            for (int i = 0; i < sections; ++i)
            {
                var k = sections - i - 1;
                var phi = Math.PI / (4 * sections) * (k * 2 + 1);

                // var alpha = Math.Sin(w0) / (2 * q) == sin_w0 * Math.Cos(phi)
                // 1 / (2 * q) = Math.Cos(phi)
                // 1 == Math.Cos(phi) * (2 * q)
                // 1 / (2 * Math.Cos(phi)) == q
                var q = 1 / (2 * Math.Cos(phi));
                filter._filters[i] = NAudio.Dsp.BiQuadFilter.HighPassFilter(sampleRate, cutoffFrequency, (float)q);
            }

            return filter;
        }
    }
}
