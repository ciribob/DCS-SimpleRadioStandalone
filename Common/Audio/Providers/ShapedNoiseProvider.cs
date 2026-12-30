using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using NAudio.Dsp;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

/// <summary>
/// Endless noise that is louder at some frequencies than at others. Each block starts as random numbers for every
/// frequency, multiplied by how loud that frequency should be. An inverse FFT turns them into sound.
/// Blocks overlap by half and fade into each other, so there is no click between them.
/// </summary>
internal sealed class ShapedNoiseProvider : ISampleProvider
{
    private const int BlockSize = 1024;
    private const int FftSize = BlockSize * 2;

    private static readonly float[] FadeIn = BuildFadeIn();

    private readonly FftProcessor _fft = new(FftSize, FftWindowType.None);
    private readonly GaussianWhiteNoise _random = new();
    private readonly float[] _amplitudes;
    private readonly float[] _randomNumbers = new float[FftSize];
    private readonly Complex[] _spectrum;
    private readonly float[] _samples = new float[FftSize];
    private readonly float[] _previousTail = new float[BlockSize];
    private readonly float[] _block = new float[BlockSize];
    private int _position = BlockSize; // the block is used up

    /// <param name="levels">In dB, for each of the <see cref="ThirdOctaves"/>.</param>
    public ShapedNoiseProvider(float[] levels, int sampleRate)
    {
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);
        _spectrum = new Complex[_fft.SpectrumLength];
        _amplitudes = new float[_fft.SpectrumLength];
        var hzPerBin = (float)sampleRate / FftSize;
        for (var bin = 1; bin < BlockSize; bin++)
        {
            // Half of the power is in the mirror image of the spectrum, and half of the rest in the imaginary part.
            _amplitudes[bin] = MathF.Sqrt(PowerPerHz(levels, bin * hzPerBin) * hzPerBin) / 2f;
        }
    }

    public WaveFormat WaveFormat { get; }

    public int Read(Span<float> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            if (_position == BlockSize) MakeBlock();

            buffer[i] = _block[_position++];
        }

        return buffer.Length;
    }

    private void MakeBlock()
    {
        _random.Read(_randomNumbers);
        for (var bin = 1; bin < BlockSize; bin++)
        {
            _spectrum[bin].X = _randomNumbers[2 * bin] * _amplitudes[bin];
            _spectrum[bin].Y = _randomNumbers[2 * bin + 1] * _amplitudes[bin];
        }

        _fft.RealInverse(_spectrum, _samples);

        for (var i = 0; i < BlockSize; i++)
        {
            _block[i] = _samples[i] * FadeIn[i] + _previousTail[i];
            _previousTail[i] = _samples[BlockSize + i] * FadeIn[BlockSize - 1 - i];
        }

        _position = 0;
    }

    /// <summary>Between the middles of two bands, the level goes from one to the other in a straight line.</summary>
    private static float PowerPerHz(float[] levels, float frequency)
    {
        var position = Math.Clamp(ThirdOctaves.BandOf(frequency), 0f, levels.Length - 1);
        var band = Math.Min((int)position, levels.Length - 2);
        var level = float.Lerp(LevelPerHz(band), LevelPerHz(band + 1), position - band);
        return MathF.Pow(10f, level / 10f);

        float LevelPerHz(int index) => levels[index] - 10f * MathF.Log10(ThirdOctaves.Width(index));
    }

    /// <summary>
    /// A quarter of a sine. With its mirror image as fade out, the loudness stays the same throughout.
    /// </summary>
    private static float[] BuildFadeIn()
    {
        var fade = new float[BlockSize];
        for (var i = 0; i < BlockSize; i++) fade[i] = MathF.Sin(MathF.PI / 2f * (i + 0.5f) / BlockSize);

        return fade;
    }
}
