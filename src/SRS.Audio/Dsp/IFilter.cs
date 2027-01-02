using System;

namespace SRS.Audio.Dsp;

internal interface IFilter
{
    public float Transform(float input);
    public void Transform(ReadOnlySpan<float> source, Span<float> destination);
}