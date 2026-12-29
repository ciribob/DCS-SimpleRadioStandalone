using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common;

public static class Constants
{
    public const int MIC_SAMPLE_RATE = 16_000;
    public const int MIC_INPUT_AUDIO_LENGTH_MS = 40;
    public const int MIC_SEGMENT_FRAMES = MIC_SAMPLE_RATE / 1_000 * MIC_INPUT_AUDIO_LENGTH_MS;
    public const int OUTPUT_SAMPLE_RATE = 48_000;
    private const int OUTPUT_AUDIO_LENGTH_MS = 40;
    public static readonly TimeSpan OutputAudioDuration = TimeSpan.FromMilliseconds(OUTPUT_AUDIO_LENGTH_MS);
    public const int OUTPUT_SEGMENT_FRAMES = OUTPUT_SAMPLE_RATE / 1_000 * OUTPUT_AUDIO_LENGTH_MS;
    public static readonly TimeSpan OUTPUT_LATENCY = TimeSpan.FromMilliseconds(40);
    public const int JITTER_BUFFER = 50; //in milliseconds
    public const int MAX_RADIOS = 11;

    //no updates will be sent if there are no changes for this number of seconds
    public const int CLIENT_UPDATE_INTERVAL_LIMIT = 180;

    public static readonly WaveFormat OutputWaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(OUTPUT_SAMPLE_RATE, 1);

    extension(TimeSpan span)
    {
        // Rounded, as a TimeSpan can't hold every number of samples: 448 at 48 kHz would come back as 447.
        public int TotalSamples(int sampleRate) => (int)Math.Round(span.TotalMilliseconds * sampleRate / 1_000);
    }

    public static TimeSpan SamplesToTimeSpan(int samples, int sampleRate)
    {
        return TimeSpan.FromMilliseconds((double)samples * 1_000 / sampleRate);
    }
}