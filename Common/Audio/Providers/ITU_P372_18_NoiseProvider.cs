using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using NAudio.Utils;
using NAudio.Wave;
using System;
using System.Numerics;
using System.Numerics.Tensors;
using System.Threading;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    // ITU-R P.372-18 7.1
    // Noise expressed as two half normal distributions, for the upper and lower deciles.
    public class ITU_P372_18_NoiseProvider : INoiseProvider
    {
        public int SampleRate { get; init; }

        // Returns zero-mean white noise scaled so that its amplitude corresponds to sqrt(Fa_linear) relative to the thermal-noise amplitude kT₀B.
        // Higher P.372 noise figure means larger amplitude.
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

            // We can do the same for the lower decile.
            var galacticAlphaLower = Alpha(galacticMedian, galacticSigmaLower);
            var manmadeAlphaLower = Alpha(manmadeMedian, manmadeRuralSigmaLower);

            var betaTotalLower = Beta(galacticAlphaLower, galacticSigmaLower) + Beta(manmadeAlphaLower, manmadeRuralSigmaLower);
            var alphaTotalLower = galacticAlphaLower + manmadeAlphaLower;

            var sigmaTotalLower = s_ITU_c * Math.Sqrt(Math.Log(1 + betaTotalLower / (alphaTotalLower * alphaTotalLower)));

            var medianTotalLower = s_ITU_c * (Math.Log(alphaTotalLower) - (sigmaTotalLower * sigmaTotalLower) / (2 * s_ITU_c_sq));

            //var zUpper = halfNormalUpper[..consumedSampleCount];
            //var zLower = halfNormalLower[..consumedSampleCount];
            var sign = distributionSign[..consumedSampleCount];

            using var noiseFigureDb = new PooledArray<float>(consumedSampleCount);
            var figureDb = noiseFigureDb.Span;


            // P.372: Fa (dB) is split into lower/upper half-normal distributions
            // around the median. Median splits probability 50/50, so pick one side.

            var vectorSize = Vector<float>.Count;
            var remainder = consumedSampleCount % vectorSize;
            var limit = consumedSampleCount - remainder;

            var medianTotalUpper_v = new Vector<float>((float)medianTotalUpper);
            var medianTotalLower_v = new Vector<float>((float)medianTotalLower);
            var sigmaTotalUpper_v = new Vector<float>((float)sigmaTotalUpper);
            var sigmaTotalLower_v = new Vector<float>((float)-sigmaTotalLower);
            for (var v = 0; v < limit; v += vectorSize)
            {
                var offset = (nuint)v;
                var upper_v = Vector.FusedMultiplyAdd(Vector.LoadUnsafe(ref halfNormalUpper[0], offset), sigmaTotalUpper_v, medianTotalUpper_v);
                var lower_v = Vector.FusedMultiplyAdd(Vector.LoadUnsafe(ref halfNormalLower[0], offset), sigmaTotalLower_v, medianTotalLower_v);

                var signGreaterOrEqualZero_v = Vector.GreaterThanOrEqual(Vector.LoadUnsafe(ref sign[0], (nuint)v), Vector<float>.Zero);

                var figureDb_v = Vector.ConditionalSelect(signGreaterOrEqualZero_v, upper_v, lower_v);
                Vector.StoreUnsafe(figureDb_v, ref figureDb[0], offset);
            }

            for (var i = limit; i < consumedSampleCount; ++i)
            {
                figureDb[i] = (float)(sign[i] >= 0 ? (medianTotalUpper + halfNormalUpper[i] * sigmaTotalUpper) : (medianTotalLower - halfNormalLower[i] * sigmaTotalLower));
            }

            // Fa is a POWER ratio in dB relative to kT0B.
            // DecibelsToLinear uses 10^(dB / 20), producing an AMPLITUDE factor.
            TensorPrimitives.Multiply(figureDb, (float)(Math.Log(10) / 20), figureDb);
            TensorPrimitives.Exp(figureDb, figureDb);
            // now figureDb contains the amplitude relative to thermal.
            TensorPrimitives.Multiply(figureDb, noise.AsSpan(0, consumedSampleCount), buffer.Slice(0, consumedSampleCount));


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
                Array.Resize(ref distributionSign, desiredLength);
            }

            _standardNormalDistribution.Read(halfNormalUpper.AsSpan(0, sampleCount));
            _standardNormalDistribution.Read(halfNormalLower.AsSpan(0, sampleCount));

            TensorPrimitives.Abs(halfNormalUpper.AsSpan(0, sampleCount), halfNormalUpper.AsSpan(0, sampleCount));
            TensorPrimitives.Abs(halfNormalLower.AsSpan(0, sampleCount), halfNormalLower.AsSpan(0, sampleCount));
            _standardNormalDistribution.Read(noise.AsSpan(0, sampleCount));
            _standardNormalDistribution.Read(distributionSign.AsSpan(0, sampleCount));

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

        private float[] distributionSign = new float[Constants.OUTPUT_SEGMENT_FRAMES];

        private int Length => noise.Length;

        private int Available { get; set; }
    }
}
