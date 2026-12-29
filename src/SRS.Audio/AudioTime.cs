using System;
using NAudio.Wave;
using SRS.Protocol;

namespace SRS.Audio;

/// <summary>Between numbers of samples and time.</summary>
internal static class AudioTime
{
    /// <summary>One radio or one voice, before it is spread over two speakers.</summary>
    public static readonly WaveFormat OutputFormat = WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1);

    /// <summary>Rounded: a TimeSpan can't hold every number of samples, so 448 at 48 kHz would come back as 447.</summary>
    public static int TotalSamples(this TimeSpan span, int sampleRate)
    {
        return (int)Math.Round(span.TotalMilliseconds * sampleRate / 1_000);
    }

    public static TimeSpan OfSamples(int samples, int sampleRate)
    {
        return TimeSpan.FromMilliseconds((double)samples * 1_000 / sampleRate);
    }
}
