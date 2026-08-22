using NAudio.Utils;
using NAudio.Wave;
using System;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    internal class SaturationProvider : ISampleProvider
    {
        private ISampleProvider source;

        private float _gainLinear;
        public float GainDB
        {
            get
            {
                return (float)Decibels.LinearToDecibels(_gainLinear);
            }
            set
            {
                _gainLinear = (float)Decibels.DecibelsToLinear(value);
            }
        }

        private float _thresholdLinear;
        public float ThresholdDB
        {
            get
            {
                return (float)Decibels.LinearToDecibels(_thresholdLinear);
            }
            set
            {
                _thresholdLinear = (float)Decibels.DecibelsToLinear(value);
            }
        }

        public WaveFormat WaveFormat => source.WaveFormat;
        public SaturationProvider(ISampleProvider source)
        {
            this.source = source;
        }

        public int Read(Span<float> buffer)
        {
            var samplesRead = source.Read(buffer);

            // https://www.elementary.audio/docs/tutorials/distortion-saturation-wave-shaping
            // simple tanh() = (e^2x - 1) / (e^2x + 1)

            var vectorSize = Vector<float>.Count;
            var remainder = samplesRead % vectorSize;
            var v_threshold = new Vector<float>(_thresholdLinear);
            var v_gain = new Vector<float>(_gainLinear);
            var v_one = Vector<float>.One;

            for (var i = 0; i < samplesRead - remainder; i += vectorSize)
            {
                var v_samples = Vector.LoadUnsafe(ref buffer[0], (nuint)(i));
                var v_samplesGain = v_samples * v_gain;
                var v_e_2samples = Vector.Exp(2 * v_samplesGain);

                var v_passing = Vector.GreaterThan<float>(Vector.Abs(v_samplesGain), v_threshold);
                
                var v_saturated = (v_e_2samples - v_one) / (v_e_2samples + v_one);

                Vector.ConditionalSelect(v_passing, v_saturated, v_samplesGain).CopyTo(buffer.Slice(i));
            }

            // at most vectorSize - 1.
            for (var i = samplesRead - remainder; i < samplesRead; ++i)
            {
                var sample = buffer[i];
                var sampleGain = sample * _gainLinear;
                var absSample = Math.Abs(sampleGain);
                if (absSample > _thresholdLinear)
                {
                    var e_2samples = (float)Math.Exp(2 * sampleGain);
                    buffer[i] = ((e_2samples - 1) / (e_2samples + 1));
                }
                else
                {
                    buffer[i] = sampleGain;
                }

            }

            return samplesRead;
        }
    }
}
