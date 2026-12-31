using System;
using NAudio.Dsp;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Dsp;

/// <summary>
/// Tracks a smoothed RMS level for a mono signal at a configurable sample rate.
/// Processing is sample-based and independent of caller block/frame sizes.
/// Voice activity gating is optional: when enabled the tracker only follows
/// detected speech; when disabled it follows any signal above the minimum level.
/// </summary>
public sealed class AudioLevelTracker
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
    private bool _hasLevel;

    public AudioLevelTracker(
        int sampleRate,
        bool useVoiceActivity = false,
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

        _voiceActivity = useVoiceActivity
            ? new VoiceActivityDetector(sampleRate, VadFrameMilliseconds)
            : null;
        _envelope = new EnvelopeFollower(attackMs, releaseMs, sampleRate);

        if (_voiceActivity != null)
            PrimeVoiceActivity();
    }

    public int SampleRate => _sampleRate;

    public float RmsLinear => _rmsLinear;

    public float RmsDb => _rmsLinear > 0f
        ? Math.Max(20f * MathF.Log10(_rmsLinear), _minLevelDb)
        : _minLevelDb;

    public bool HasLevel => _hasLevel;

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
        var hasLevel = _hasLevel;

        for (var i = 0; i < samples.Length; i++)
        {
            var sample = samples[i];
            var square = (double)sample * sample;
            meanSquare += coefficient * (square - meanSquare);
            var rms = MathF.Sqrt((float)Math.Max(0d, meanSquare));
            var voiceActive = voiceActivity == null || voiceActivity.Process(sample);
            var active = voiceActive && rms >= minLevel;
            if (active)
            {
                level = envelope.ProcessRectified(rms);
                hasLevel = true;
            }
        }

        _meanSquare = meanSquare;
        _rmsLinear = level;
        _hasLevel = hasLevel;
    }

    public void Reset()
    {
        _meanSquare = 0d;
        _rmsLinear = 0f;
        _hasLevel = false;
        _envelope.Reset();
        if (_voiceActivity != null)
        {
            _voiceActivity.Reset();
            PrimeVoiceActivity();
        }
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
