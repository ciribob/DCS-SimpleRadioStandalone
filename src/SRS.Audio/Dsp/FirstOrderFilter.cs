using System;

namespace SRS.Audio.Dsp;

// https://dsp.stackexchange.com/a/93451
internal class FirstOrderFilter : IFilter
{
    private double _b0;
    private double _b1;
    private double _a1;

    private float _x_n1;
    private float _y_n1;

    private void SetCoefficients(double aa0, double bb0, double bb1, double aa1)
    {
        _b0 = bb0 / aa0;
        _b1 = bb1 / aa0;
        _a1 = aa1 / aa0;
    }

    public static FirstOrderFilter LowPass(float sampleRate, float cutoffFrequency)
    {
        // H(s) = 1 / (1 + s)
        var filter = new FirstOrderFilter();
        var w0 = 2 * Math.PI * cutoffFrequency / sampleRate;
        var (sinw0, cosw0) = Math.SinCos(w0);

        var a0 = sinw0 + 1 + cosw0;
        var a1 = sinw0 - 1 - cosw0;
        var b0 = sinw0;
        var b1 = sinw0;

        filter.SetCoefficients(a0, b0, b1, a1);
        return filter;
    }

    public static FirstOrderFilter HighPass(float sampleRate, float cutoffFrequency)
    {
        // H(s) = s / (1 + s)
        var filter = new FirstOrderFilter();
        var w0 = 2 * Math.PI * cutoffFrequency / sampleRate;
        var (sinw0, cosw0) = Math.SinCos(w0);

        var a0 = sinw0 + 1 + cosw0;
        var a1 = sinw0 - 1 - cosw0;
        var b0 = 1 + cosw0;
        var b1 = -1 - cosw0;

        filter.SetCoefficients(a0, b0, b1, a1);
        return filter;
    }

    public float Transform(float input)
    {
        _y_n1 = (float)(_b0 * input + _b1 * _x_n1 - _a1 * _y_n1);
        _x_n1 = input;

        return _y_n1;
    }

    public void Transform(ReadOnlySpan<float> source, Span<float> destination)
    {
        if (destination.Length < source.Length)
            throw new ArgumentException("Destination must be at least as long as source.", nameof(destination));

        // locals help the compiler to make this fast
        var (a1, b0, b1) = (_a1, _b0, _b1);
        var (x, y) = (_x_n1, _y_n1);
        for (var i = 0; i < source.Length; i++)
        {
            var sample = source[i];
            y = (float)(b0 * sample + b1 * x - a1 * y);
            x = sample;
            destination[i] = y;
        }

        (_x_n1, _y_n1) = (x, y);
    }
}
