using System;

namespace SRS.Audio.Dsp;

// Source: https://github.com/naudio/NAudio/blob/master/NAudio.Core/Dsp/EnvelopeDetector.cs
internal class EnvelopeDetector
{
    private double _sampleRate;
    private double _ms;
    private double _coeff;

    public EnvelopeDetector() : this(1.0, 44100.0)
    {
    }

    public EnvelopeDetector(double ms, double sampleRate)
    {
        System.Diagnostics.Debug.Assert(sampleRate > 0.0);
        System.Diagnostics.Debug.Assert(ms > 0.0);
        _sampleRate = sampleRate;
        _ms = ms;
        SetCoef();
    }

    public double TimeConstant
    {
        get => _ms;
        set
        {
            System.Diagnostics.Debug.Assert(value > 0.0);
            _ms = value;
            SetCoef();
        }
    }

    public double SampleRate
    {
        get => _sampleRate;
        set
        {
            System.Diagnostics.Debug.Assert(value > 0.0);
            _sampleRate = value;
            SetCoef();
        }
    }

    public double Run(double inValue, double state)
    {
        return inValue + _coeff * (state - inValue);
    }

    private void SetCoef()
    {
        _coeff = Math.Exp(-1.0 / (0.001 * _ms * _sampleRate));
    }
}

internal class AttRelEnvelope
{
    // DC offset to prevent denormal
    protected const double DC_OFFSET = 1.0E-25;

    private readonly EnvelopeDetector _attack;
    private readonly EnvelopeDetector _release;

    public AttRelEnvelope(double attackMilliseconds, double releaseMilliseconds, double sampleRate)
    {
        _attack = new EnvelopeDetector(attackMilliseconds, sampleRate);
        _release = new EnvelopeDetector(releaseMilliseconds, sampleRate);
    }

    public double Attack
    {
        get => _attack.TimeConstant;
        set => _attack.TimeConstant = value;
    }

    public double Release
    {
        get => _release.TimeConstant;
        set => _release.TimeConstant = value;
    }

    public double SampleRate
    {
        get => _attack.SampleRate;
        set => _attack.SampleRate = _release.SampleRate = value;
    }

    public double Run(double inValue, double state)
    {
        // assumes that:
        // positive delta = attack
        // negative delta = release
        // good for linear & log values
        return inValue > state ? _attack.Run(inValue, state) : _release.Run(inValue, state);
    }
}
