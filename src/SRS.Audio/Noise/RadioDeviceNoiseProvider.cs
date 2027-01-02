using System;
using SRS.Protocol;

namespace SRS.Audio.Noise;

internal class RadioDeviceNoiseProvider : INoiseProvider
{
    public int SampleRate { get; init; }

    public void Advance(TimeSpan duration)
    {
        var sampleCount = duration.TotalSamples(SampleRate);

        // Allow growing larger as needed, but make sure we don't keep a larger than needed buffer for more than required.
        var desiredLength = Math.Max(sampleCount, Constants.OUTPUT_SEGMENT_FRAMES);
        if (Length != desiredLength)
        {
            Array.Resize(ref _noise, desiredLength);
        }

        _standardNormalDistribution.Read(_noise.AsSpan(0, sampleCount));
        Available = sampleCount;
    }

    public int Read(Span<float> buffer, double carrierFrequency)
    {
        var consumedSampleCount = Math.Min(buffer.Length, Available);
        _noise.AsSpan(0, consumedSampleCount).CopyTo(buffer);
        return consumedSampleCount;
    }

    private float[] _noise = new float[Constants.OUTPUT_SEGMENT_FRAMES];
    private int Length => _noise.Length;
    private int Available { get; set; }
    private readonly GaussianWhiteNoise _standardNormalDistribution = new();
}