using NAudio.Wave;
using System;
using System.Numerics.Tensors;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

//From https://raw.githubusercontent.com/naudio/NAudio/master/NAudio/Wave/SampleProviders/VolumeSampleProvider.cs
public class VolumeSampleProviderWithPeak : ISampleProvider
{
    public delegate void SamplePeak(float peak);

    private readonly SamplePeak _samplePeak;
    private readonly ISampleProvider source;

    /// <summary>
    ///     Initializes a new instance of VolumeSampleProvider
    /// </summary>
    /// <param name="source">Source Sample Provider</param>
    public VolumeSampleProviderWithPeak(ISampleProvider source, SamplePeak samplePeak)
    {
        this.source = source;
        _samplePeak = samplePeak;
        Volume = 1.0f;
    }

    /// <summary>
    ///     Allows adjusting the volume, 1.0f = full volume
    /// </summary>
    public float Volume { get; set; }

    /// <summary>
    ///     WaveFormat
    /// </summary>
    public WaveFormat WaveFormat => source.WaveFormat;

    /// <summary>
    ///     Reads samples from this sample provider
    /// </summary>
    /// <param name="buffer">Sample buffer</param>
    /// <param name="offset">Offset into sample buffer</param>
    /// <param name="sampleCount">Number of samples desired</param>
    /// <returns>Number of samples read</returns>
    public int Read(Span<float> buffer)
    {
        var samplesRead = source.Read(buffer);

        var readBuffer = buffer.Slice(0, samplesRead);
        TensorPrimitives.Multiply(readBuffer, Volume, readBuffer);
        var peak = samplesRead > 0
            ? TensorPrimitives.MaxMagnitudeNumber(readBuffer)
            : 0f;

        _samplePeak(peak);

        return samplesRead;
    }
}