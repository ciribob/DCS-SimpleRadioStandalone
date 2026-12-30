using System;
using NAudio.Dsp;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Cockpit;

/// <summary>
/// Endless noise with any spectrum, for one range of frequencies. Every block is made from random numbers, so it never
/// repeats. Blocks overlap by half, so that the spectrum can change from one to the next without a click.
/// </summary>
internal sealed class ShapedNoise(int firstBin, int endBin, Random random)
{
    public const int BlockSize = 1024;
    public const int BinCount = BlockSize; // half of the FFT, the other half mirrors it

    private const int FftSize = BlockSize * 2;
    private static readonly int FftOrder = int.Log2(FftSize);

    private readonly Complex[] _spectrum = new Complex[FftSize];
    private readonly float[] _overlap = new float[BlockSize];

    /// <param name="amplitudes">For every bin: the root of the power within it.</param>
    public void Read(ReadOnlySpan<float> amplitudes, Span<float> block)
    {
        Array.Clear(_spectrum);
        for (var bin = Math.Max(1, firstBin); bin < Math.Min(endBin, BinCount); bin++)
        {
            // Together with its mirror image this has the wanted power on average.
            var real = Gaussian() * amplitudes[bin] / 2f;
            var imaginary = Gaussian() * amplitudes[bin] / 2f;
            _spectrum[bin] = new Complex { X = real, Y = imaginary };
            _spectrum[FftSize - bin] = new Complex { X = real, Y = -imaginary };
        }

        FastFourierTransform.FFT(false, FftOrder, _spectrum);

        for (var i = 0; i < BlockSize; i++)
        {
            // The squares of both add up to 1, so the loudness stays the same throughout.
            var (fadeIn, fadeOut) = MathF.SinCos(MathF.PI / 2f * (i + 0.5f) / BlockSize);
            block[i] = _spectrum[i].X * fadeIn + _overlap[i];
            _overlap[i] = _spectrum[i + BlockSize].X * fadeOut;
        }
    }

    private float Gaussian()
    {
        var radius = Math.Sqrt(-2.0 * Math.Log(1.0 - random.NextDouble()));
        return (float)(radius * Math.Cos(Math.Tau * random.NextDouble()));
    }
}
