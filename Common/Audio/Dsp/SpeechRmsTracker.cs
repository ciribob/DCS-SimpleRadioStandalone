using System;
using NAudio.Dsp;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Dsp;

/// <summary>
/// Tracks a smoothed speech RMS level for a mono signal at a configurable sample rate.
/// Processing is sample-based and independent of caller block/frame sizes.
/// </summary>
public sealed class SpeechRmsTracker
{
    private const float VadFrameMilliseconds = 20f;

    private readonly int _sampleRate;
    private readonly float _minLevelDb;
    private readonly float _minLevelLinear;
    private readonly float _rmsCoefficient;
    private readonly VoiceActivityDetector _voiceActivity;
    private readonly EnvelopeFollower _envelope;

    private double _meanSquare;
    private float _rmsLinear;

    public SpeechRmsTracker(
        int sampleRate,
        float rmsWindowMs = 50f,
        float attackMs = 20f,
        float releaseMs = 1500f,
        float minLevelDb = -60f)
    {
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate), "Sample rate must be positive.");
        if (rmsWindowMs <= 0f)
            throw new ArgumentOutOfRangeException(nameof(rmsWindowMs), "RMS window must be positive.");
        if (attackMs <= 0f)
            throw new ArgumentOutOfRangeException(nameof(attackMs), "Attack time must be positive.");
        if (releaseMs <= 0f)
            throw new ArgumentOutOfRangeException(nameof(releaseMs), "Release time must be positive.");

        _sampleRate = sampleRate;
        _minLevelDb = minLevelDb;
        _minLevelLinear = (float)Math.Pow(10d, minLevelDb / 20d);
        _rmsCoefficient = (float)(1d - Math.Exp(-1d / (sampleRate * (rmsWindowMs / 1000d))));

        _voiceActivity = new VoiceActivityDetector(sampleRate, VadFrameMilliseconds);
        _envelope = new EnvelopeFollower(attackMs, releaseMs, sampleRate);

        PrimeVoiceActivity();
    }

    public int SampleRate => _sampleRate;

    public float RmsLinear => _rmsLinear;

    public float RmsDb => _rmsLinear > 0f
        ? Math.Max(20f * MathF.Log10(_rmsLinear), _minLevelDb)
        : _minLevelDb;

    public void Process(ReadOnlySpan<float> samples)
    {
        if (samples.IsEmpty)
            return;

        var meanSquare = _meanSquare;
        var coefficient = _rmsCoefficient;
        var minLevel = _minLevelLinear;
        var voiceActivity = _voiceActivity;
        var envelope = _envelope;
        var level = _rmsLinear;

        for (var i = 0; i < samples.Length; i++)
        {
            var sample = samples[i];
            var square = (double)sample * sample;
            meanSquare += coefficient * (square - meanSquare);
            var rms = MathF.Sqrt((float)Math.Max(0d, meanSquare));
            var active = voiceActivity.Process(sample) && rms >= minLevel;
            if (active)
                level = envelope.ProcessRectified(rms);
        }

        _meanSquare = meanSquare;
        _rmsLinear = level;
    }

    public void Reset()
    {
        _meanSquare = 0d;
        _rmsLinear = 0f;
        _envelope.Reset();
        _voiceActivity.Reset();
        PrimeVoiceActivity();
    }

    private void PrimeVoiceActivity()
    {
        // Initialize the adaptive noise floor with silence so a transmission that
        // starts with speech is not mistaken for the noise floor.
        var frameSamples = Math.Max(1, (int)Math.Round(_sampleRate * VadFrameMilliseconds / 1000d));
        for (var i = 0; i < frameSamples; i++)
            _voiceActivity.Process(0f);
    }
}
