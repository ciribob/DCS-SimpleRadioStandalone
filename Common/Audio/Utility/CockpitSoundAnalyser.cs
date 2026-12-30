using System;
using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using NAudio.Dsp;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;

/// <summary>
/// Makes a <see cref="CockpitSoundModel"/> from a recording in which nothing changes. SRS itself doesn't use it, only
/// tools/MakeCockpitSound.cs does.
/// </summary>
public static class CockpitSoundAnalyser
{
    private const int FftSize = 16384;
    private const int MaximumTones = 8; // the strongest. The others stay part of the noise
    private const int RotorSteps = 24;

    /// <param name="bladesPerSecond">For helicopters: roughly, it is searched within 10%. 0 for planes.</param>
    public static CockpitSoundModel Analyse(float[] recording, int sampleRate, float bladesPerSecond = 0f)
    {
        if (recording.Length < sampleRate * 3) throw new ArgumentException("The recording is shorter than 3 seconds");

        var power = AveragePower(recording);
        var hzPerBin = (float)sampleRate / FftSize;
        var total = power.Sum();
        var tones = FindTones(power, hzPerBin).OrderByDescending(tone => tone.Power).Take(MaximumTones).ToList();
        foreach (var tone in tones) RemoveFrom(power, tone);

        return new CockpitSoundModel
        {
            Noise = Enumerable.Range(0, ThirdOctaves.Count)
                .Select(band => ToLevel(PowerInBand(power, band, hzPerBin) / total)).ToArray(),
            Tones = tones.OrderBy(tone => tone.Frequency)
                .Select(tone => new CockpitSoundModel.Tone(MathF.Round(tone.Frequency, 1), ToLevel(tone.Power / total)))
                .ToArray(),
            Rotor = bladesPerSecond > 0f ? FindRotorBeat(recording, sampleRate, bladesPerSecond) : null,
        };
    }

    /// <summary>How much power there is at each frequency, averaged over the recording.</summary>
    private static double[] AveragePower(float[] recording)
    {
        var fft = new FftProcessor(FftSize, FftWindowType.Hann);
        var spectrum = new Complex[fft.SpectrumLength];
        var power = new double[fft.SpectrumLength];
        for (var start = 0; start + FftSize <= recording.Length; start += FftSize / 4)
        {
            fft.RealForward(recording.AsSpan(start, FftSize), spectrum);
            for (var bin = 1; bin < power.Length; bin++)
                power[bin] += spectrum[bin].X * spectrum[bin].X + spectrum[bin].Y * spectrum[bin].Y;
        }

        return power;
    }

    /// <summary>Narrow peaks that stand out from the noise next to them.</summary>
    private static IEnumerable<Peak> FindTones(double[] power, float hzPerBin)
    {
        var noise = NoiseWithoutPeaks(power, hzPerBin);
        for (var bin = (int)(40 / hzPerBin); bin < (int)(15000 / hzPerBin); bin++)
        {
            if (power[bin] < noise[bin] * 5) continue;

            var first = bin;
            while (power[bin] > noise[bin] * 2) bin++;

            var peak = Enumerable.Range(first, bin - first).Select(i => (Bin: i, Power: power[i] - noise[i])).ToList();
            var sum = peak.Sum(p => p.Power);
            var middle = peak.Sum(p => p.Bin * p.Power) / sum;
            yield return new Peak((float)middle * hzPerBin, sum, first, noise[first..bin]);
        }
    }

    /// <summary>The median of the neighbours: a few high peaks don't change that.</summary>
    private static double[] NoiseWithoutPeaks(double[] power, float hzPerBin)
    {
        var noise = new double[power.Length];
        for (var bin = 0; bin < power.Length; bin++)
        {
            var reach = (int)Math.Max(12 / hzPerBin, bin * 0.06f);
            var neighbours = power[Math.Max(1, bin - reach)..Math.Min(power.Length, bin + reach + 1)];
            Array.Sort(neighbours);
            noise[bin] = neighbours[neighbours.Length / 2];
        }

        return noise;
    }

    private static void RemoveFrom(double[] power, Peak peak) => peak.Noise.CopyTo(power, peak.FirstBin);

    private static double PowerInBand(double[] power, int band, float hzPerBin)
    {
        var half = MathF.Pow(2f, 1f / 6f);
        var first = (int)MathF.Round(ThirdOctaves.Frequency(band) / half / hzPerBin);
        var end = Math.Max(first + 1, (int)MathF.Round(ThirdOctaves.Frequency(band) * half / hzPerBin));
        return power[first..end].Average() * ThirdOctaves.Width(band) / hzPerBin;
    }

    /// <summary>Tries rotor speeds. At the right one, the loud moments of all blades fall together.</summary>
    private static CockpitSoundModel.RotorBeat FindRotorBeat(float[] recording, int sampleRate, float bladesPerSecond)
    {
        var loudness = LoudnessPerMillisecond(recording, sampleRate);
        var best = Enumerable.Range(-100, 201)
            .Select(step => bladesPerSecond * (1f + step / 1000f))
            .Select(rate => (BladesPerSecond: rate, Beat: AverageBeat(loudness, rate)))
            .MaxBy(candidate => candidate.Beat.Sum(value => value * value));

        // From power to loudness, with an average power of 1.
        var average = best.Beat.Average();
        var beat = best.Beat.Select(value => (float)Math.Round(Math.Sqrt(value / average), 2)).ToArray();
        return new CockpitSoundModel.RotorBeat(MathF.Round(best.BladesPerSecond, 2), beat);
    }

    private static double[] LoudnessPerMillisecond(float[] recording, int sampleRate)
    {
        // The deepest noise doesn't beat, and would hide it.
        var highPass = BiQuadFilter.HighPassFilter(sampleRate, 150f, 0.707f);
        return recording.Select(highPass.Transform).Chunk(sampleRate / 1000)
            .Select(part => part.Average(sample => (double)sample * sample)).ToArray();
    }

    private static double[] AverageBeat(double[] loudness, float bladesPerSecond)
    {
        var sums = new double[RotorSteps];
        var counts = new int[RotorSteps];
        for (var i = 0; i < loudness.Length; i++)
        {
            var step = (int)(i * bladesPerSecond / 1000.0 % 1.0 * RotorSteps);
            sums[step] += loudness[i];
            counts[step]++;
        }

        return sums.Zip(counts, (sum, count) => sum / Math.Max(1, count)).ToArray();
    }

    private static float ToLevel(double power) => MathF.Round(10f * MathF.Log10((float)Math.Max(power, 1e-9)), 1);

    private sealed record Peak(float Frequency, double Power, int FirstBin, double[] Noise);
}
