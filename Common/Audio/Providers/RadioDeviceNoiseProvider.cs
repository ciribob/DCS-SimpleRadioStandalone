using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    public class RadioDeviceNoiseProvider : INoiseProvider
    {
        public int SampleRate { get; init; }

        public void Advance(TimeSpan duration)
        {
            var sampleCount = duration.TotalSamples(SampleRate);

            // Allow growing larger as needed, but make sure we don't keep a larger than needed buffer for more than required.
            var desiredLength = Math.Max(sampleCount, Constants.OUTPUT_SEGMENT_FRAMES);
            if (Length != desiredLength)
            {
                Array.Resize(ref noise, desiredLength);
            }

            standardNormalDistribution.Read(noise.AsSpan(0, sampleCount));
            Available = sampleCount;
        }

        public int Read(Span<float> buffer, double carrierFrequency)
        {
            var consumedSampleCount = Math.Min(buffer.Length, Available);
            noise.AsSpan(0, consumedSampleCount).CopyTo(buffer);
            return consumedSampleCount;
        }

        private float[] noise = new float[Constants.OUTPUT_SEGMENT_FRAMES];
        private int Length => noise.Length;
        private int Available { get; set; }
        private readonly GaussianWhiteNoise standardNormalDistribution = new();
    }
}
