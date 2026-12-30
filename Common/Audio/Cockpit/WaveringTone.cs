using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Cockpit;

/// <summary>A whistle. The wider it is, the more its loudness and pitch waver.</summary>
internal sealed class WaveringTone
{
    private const int StepSize = 32; // it doesn't waver faster than this many samples

    private readonly Random _random;
    private readonly int _sampleRate;
    private readonly float _wander;
    private double _phase;
    private float _sine;
    private float _cosine;
    private float _gain;

    public WaveringTone(float width, int sampleRate, Random random)
    {
        _random = random;
        _sampleRate = sampleRate;
        _wander = Math.Min(1f, MathF.Tau * width * StepSize / sampleRate);
        _phase = random.NextDouble();
        (_sine, _cosine) = _wander > 0f ? (Gaussian(), Gaussian()) : (MathF.Sqrt(2f), 0f);
    }

    /// <param name="gain">The wanted RMS. It changes gradually from that of the last call.</param>
    public void AddTo(Span<float> buffer, float frequency, float gain)
    {
        var step = (double)frequency / _sampleRate;
        var (stepSine, stepCosine) = MathF.SinCos((float)(Math.Tau * step));
        var gainStep = (gain - _gain) / buffer.Length;
        for (var start = 0; start < buffer.Length; start += StepSize)
        {
            var part = buffer[start..Math.Min(start + StepSize, buffer.Length)];
            var (nextSine, nextCosine) = NextAmplitudes();
            var (sine, cosine) = MathF.SinCos((float)(Math.Tau * _phase));
            for (var i = 0; i < part.Length; i++)
            {
                var progress = (float)i / part.Length;
                part[i] += _gain * (float.Lerp(_sine, nextSine, progress) * sine
                                    + float.Lerp(_cosine, nextCosine, progress) * cosine);
                _gain += gainStep;

                // Turning by one step is much faster than calculating every sine.
                (sine, cosine) = (sine * stepCosine + cosine * stepSine, cosine * stepCosine - sine * stepSine);
            }

            (_sine, _cosine) = (nextSine, nextCosine);
            _phase = (_phase + part.Length * step) % 1.0;
        }

        _gain = gain;
    }

    private (float Sine, float Cosine) NextAmplitudes()
    {
        if (_wander == 0f) return (_sine, _cosine);

        // A random walk that is pulled back to 0, and keeps the same average power.
        var keep = 1f - _wander;
        var push = MathF.Sqrt(1f - keep * keep);
        return (keep * _sine + push * Gaussian(), keep * _cosine + push * Gaussian());
    }

    private float Gaussian()
    {
        var radius = Math.Sqrt(-2.0 * Math.Log(1.0 - _random.NextDouble()));
        return (float)(radius * Math.Cos(Math.Tau * _random.NextDouble()));
    }
}
