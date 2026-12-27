using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using NAudio.Utils;
using NAudio.Wave;
using System;
using System.Numerics.Tensors;
using System.Threading;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    // ITU-R P.372-18 7.1
    // Noise expressed as two half normal distributions, for the upper and lower deciles.
    public class ITU_P372_18_NoiseProvider : INoiseProvider
    {
        public int SampleRate { get; init; }
        public int Read(Span<float> buffer, double carrierFrequency)
        {
            var consumedSampleCount = Math.Min(buffer.Length, Available);
            // Galactic.
            var galacticMedian = MedianGalacticNoiseFiguredB(carrierFrequency);
            var manmadeMedian = MedianManMadeRuralNoiseFiguredB(carrierFrequency);

            var galacticAlphaUpper = Alpha(galacticMedian, galacticSigmaUpper);
            var manmadeAlphaUpper = Alpha(manmadeMedian, manmadeRuralSigmaUpper);

            var betaTotalUpper = Beta(galacticAlphaUpper, galacticSigmaUpper) + Beta(manmadeAlphaUpper, manmadeRuralSigmaUpper);
            var alphaTotalUpper = galacticAlphaUpper + manmadeAlphaUpper;

            var sigmaTotalUpper = s_ITU_c * Math.Sqrt(Math.Log(1 + betaTotalUpper / (alphaTotalUpper * alphaTotalUpper)));

            var medianTotalUpper = s_ITU_c * (Math.Log(alphaTotalUpper) - (sigmaTotalUpper * sigmaTotalUpper) / (2 * s_ITU_c_sq));

            // Now we can scale and compute the upper decile.
            using var upperNoisedB = new PooledArray<float>(consumedSampleCount);
            upperNoisedB.Span.Clear();
            TensorPrimitives.Add(upperNoisedB.Span, (float)Decibels.DecibelsToLinear(medianTotalUpper), upperNoisedB.Span);
            TensorPrimitives.FusedMultiplyAdd(halfNormalUpper.AsSpan(0, consumedSampleCount), (float)Decibels.DecibelsToLinear(sigmaTotalUpper), upperNoisedB.Span, upperNoisedB.Span);

            // We can do the same for the lower decile.
            var galacticAlphaLower = Alpha(galacticMedian, galacticSigmaLower);
            var manmadeAlphaLower = Alpha(manmadeMedian, manmadeRuralSigmaLower);

            var betaTotalLower = Beta(galacticAlphaLower, galacticSigmaLower) + Beta(manmadeAlphaLower, manmadeRuralSigmaLower);
            var alphaTotalLower = galacticAlphaLower + manmadeAlphaLower;

            var sigmaTotalLower = s_ITU_c * Math.Sqrt(Math.Log(1 + betaTotalLower / (alphaTotalLower * alphaTotalLower)));

            var medianTotalLower = s_ITU_c * (Math.Log(alphaTotalLower) - (sigmaTotalLower * sigmaTotalLower) / (2 * s_ITU_c_sq));

            // Now we can scale and compute the upper decile.
            using var lowerNoisedB = new PooledArray<float>(consumedSampleCount);
            lowerNoisedB.Span.Clear();
            TensorPrimitives.Add(lowerNoisedB.Span, (float)Decibels.DecibelsToLinear(medianTotalLower), lowerNoisedB.Span);
            TensorPrimitives.FusedMultiplyAdd(halfNormalLower.AsSpan(0, consumedSampleCount), (float)Decibels.DecibelsToLinear(sigmaTotalLower), lowerNoisedB.Span, lowerNoisedB.Span);

            // Merge the two halves!
            TensorPrimitives.Add(lowerNoisedB.Span, upperNoisedB.Span, upperNoisedB.Span);

            // We want to express this as being *relative* to individual signals RMS.
            // To do so, we would use output[i] = signal[i] + noise[i], where noise[i] = [ signalRms / 10^(noiseDB[i] / 20) ] * noise[i].
            // We can bundle the term, so that all signals could/can individually compute against the best RMS - noise[i] /= noiseDB[i].
            // This makes the noise relative to the signal's own power, which *should* help avoid issues based on the different setups.

            // You just have to remember to multiply by the signal's RMS for whichever it is you want to check against.
            TensorPrimitives.Divide(noise.AsSpan(0, consumedSampleCount), upperNoisedB.Span, buffer);

            return consumedSampleCount;
        }
        public void Advance(TimeSpan duration)
        {
            var sampleCount = duration.TotalSamples(SampleRate);

            // Allow growing larger as needed, but make sure we don't keep a larger than needed buffer for more than required.
            var desiredLength = Math.Max(sampleCount, Constants.OUTPUT_SEGMENT_FRAMES);
            if (Length != desiredLength)
            {
                Array.Resize(ref halfNormalUpper, desiredLength);
                Array.Resize(ref halfNormalLower, desiredLength);
                Array.Resize(ref noise, desiredLength);
            }

            _standardNormalDistribution.Read(halfNormalUpper.AsSpan(0, sampleCount));
            _standardNormalDistribution.Read(halfNormalLower.AsSpan(0, sampleCount));

            TensorPrimitives.Abs(halfNormalUpper.AsSpan(0, sampleCount), halfNormalUpper.AsSpan(0, sampleCount));
            TensorPrimitives.Abs(halfNormalLower.AsSpan(0, sampleCount), halfNormalLower.AsSpan(0, sampleCount));
            _standardNormalDistribution.Read(noise.AsSpan(0, sampleCount));

            Available = sampleCount;

        }
        private static readonly double s_ITU_c = 10 / Math.Log(10);
        private static readonly double s_ITU_c_sq = s_ITU_c * s_ITU_c;

        #region Galactic
        private const double galacticSigmaUpper = 2;
        private const double galacticSigmaLower = 2;

        private static double Alpha(double median, double sigma)
        {
            // exp(F_am / c + sigma^2 / (2c^2))
            return Math.Exp(median / s_ITU_c + (sigma * sigma) / (2 * s_ITU_c_sq));
        }

        private static double Beta(double alpha, double sigma)
        {
            // alpha^2 * [ exp(sigma^2 / c^2) - 1 ]
            return alpha * alpha * (Math.Exp((sigma * sigma) / s_ITU_c_sq) - 1);
        }

        private static double MedianGalacticNoiseFiguredB(double frequencyHz)
        {
            // Rec. ITU-R P.372-18 4.1
            return 52 - 23 * Math.Log10(frequencyHz / RadioCalculator.MHz);
        }
        #endregion Galactic

        #region Man-made

        // ITU P.372-18 TABLE 2
        private const double manmadeRuralSigmaUpper = 6.8;
        private const double manmadeRuralSigmaLower = 6.8;

        private static double MedianManMadeRuralNoiseFiguredB(double frequencyHz)
        {
            var c = 67.2;
            var d = 27.7;
            return c - d * Math.Log10(frequencyHz / RadioCalculator.MHz);
        }
        #endregion Man-made

        private readonly GaussianWhiteNoise _standardNormalDistribution = new();
        private float[] halfNormalUpper = new float[Constants.OUTPUT_SEGMENT_FRAMES];
        private float[] halfNormalLower = new float[Constants.OUTPUT_SEGMENT_FRAMES];
        private float[] noise = new float[Constants.OUTPUT_SEGMENT_FRAMES];

        private int Length => noise.Length;

        private int Available { get; set; }
    }
}
