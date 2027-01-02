using System;
using System.Threading.Tasks;
using NAudio.Effects;
using SRS.Audio.Effects;
using SRS.Audio.RadioModels;
using SRS.Protocol.Player;

namespace SRS.Audio.Receiving;

/// <summary>The cockpit of one sender, which repeats, as loud as it is there compared with their voice.</summary>
internal sealed class AmbientProvider
{
    // Typical decoded voice RMS. Used only while the sender has not
    // produced a measurable voice level, so open-mic ambient is still audible.
    internal static readonly float DefaultVoiceReferenceRms = (float)Decibels.DecibelsToLinear(-22d);

    // The voice tracker attacks quickly (20 ms) to follow syllables. Ambient gain
    // follows a slower reference so it tracks phrase loudness without pumping.
    private static readonly TimeSpan ReferenceAttack = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan ReferenceRelease = TimeSpan.FromSeconds(1.0);

    // Wait for the voice tracker's first envelope to settle before accepting
    // its measured level as the ambient reference.
    private static readonly TimeSpan InitialReferenceSettle = TimeSpan.FromMilliseconds(100);

    // Smoothly duck from the open-mic fallback level once the first measured
    // voice level replaces it.
    private static readonly TimeSpan InitialReferenceDuck = TimeSpan.FromSeconds(0.05);

    private readonly IClientAudioContext _context;
    private readonly GainEffect _gain = new();
    private readonly double _startAt;
    private IAudioEffect _ambientPreMic;
    private float _ambientRms;
    private Task<float> _ambientRmsTask;
    private float _duckBlend;
    private float _duckStartGain;
    private bool _gainPrimed;
    private bool _hasMeasuredVoice;
    private bool _hasPendingVoice;
    private bool _hasRenderedGain;
    private float _lastGain;
    private TimeSpan _pendingVoiceElapsed;
    private float _pendingVoiceRms;
    private CachedEffectProvider _sound;
    private StationModel _station;
    private string _track;
    private float _voiceRms = DefaultVoiceReferenceRms;

    /// <param name="startAt">Where the sound starts, from 0 to 1, so that not everybody's is at the same place.</param>
    public AmbientProvider(IClientAudioContext context, double startAt)
    {
        if (!double.IsFinite(startAt) || startAt < 0d || startAt >= 1d)
            throw new ArgumentOutOfRangeException(nameof(startAt), startAt, "It has to be at least 0 and less than 1.");

        _context = context;
        _startAt = startAt;
        _gain.Configure(AudioTime.OutputFormat);
    }

    /// <summary>The next stretch of it, or silence. It goes on while it can't be heard.</summary>
    /// <param name="voiceRms">How loud the voice is now. 0 if that isn't known.</param>
    public void Render(StationModel station, Ambient ambient, float voiceRms, Span<float> audio)
    {
        if (audio.IsEmpty) return;
        audio.Clear();

        if (!ReferenceEquals(_station, station) && !Enter(station)) return;
        if (!IsMeasured()) return;

        _sound ??= Load(_track);
        if (_sound is not { Active: true })
        {
            _ambientRms = 0f;
            return;
        }

        var duration = AudioTime.OfSamples(audio.Length, AudioTime.OutputFormat.SampleRate);
        FollowVoice(voiceRms, duration);

        var gain = TargetGain(ambient);
        _gain.LinearGain = Duck(gain, duration);
        _lastGain = gain;
        _hasRenderedGain = true;

        if (!_gainPrimed) Prime(audio);

        var read = audio[.._sound.Read(audio)];
        _ambientPreMic.Process(read);
        _gain.Process(read);
    }

    /// <returns>Whether there is anything to hear.</returns>
    private bool Enter(StationModel station)
    {
        _station = station;
        _ambientPreMic = station?.CreateAmbientPreMicEffect();
        if (!_hasMeasuredVoice)
        {
            _hasPendingVoice = false;
            _pendingVoiceElapsed = TimeSpan.Zero;
            _pendingVoiceRms = 0f;
        }

        var track = station?.AmbientTrack;
        if (track != _track || string.IsNullOrEmpty(track)) _sound = null;
        _track = track;
        _ambientRms = 0f;
        _ambientRmsTask = string.IsNullOrEmpty(track) ? null : station.MeasureAmbientAsync(_context.Sounds.Effects);
        return _ambientRmsTask != null;
    }

    private bool IsMeasured()
    {
        if (_ambientRmsTask == null) return !string.IsNullOrEmpty(_track);
        if (!_ambientRmsTask.IsCompleted) return false;

        _ambientRms = _ambientRmsTask.IsCompletedSuccessfully ? _ambientRmsTask.Result : 0f;
        _ambientRmsTask = null;
        return true;
    }

    private CachedEffectProvider Load(string track)
    {
        var effect = _context.Sounds.Effects.GetAmbientEffect(track);
        var sound = new CachedEffectProvider(effect);
        sound.Seek((int)(_startAt * (effect.AudioEffectFloat?.Length ?? 0)));
        return sound;
    }

    private void FollowVoice(float rms, TimeSpan duration)
    {
        if (!(rms > 0f) || !float.IsFinite(rms)) return;

        if (_hasMeasuredVoice)
        {
            var timeConstant = rms > _voiceRms ? ReferenceAttack : ReferenceRelease;
            _voiceRms += (float)((rms - _voiceRms) * (1d - Math.Exp(-duration / timeConstant)));
            return;
        }

        _pendingVoiceRms = _hasPendingVoice ? Math.Max(_pendingVoiceRms, rms) : rms;
        if (!_hasPendingVoice) _pendingVoiceElapsed = TimeSpan.Zero;
        _hasPendingVoice = true;

        _pendingVoiceElapsed += duration;
        if (_pendingVoiceElapsed < InitialReferenceSettle) return;

        _hasPendingVoice = false;
        _hasMeasuredVoice = true;
        if (_hasRenderedGain && _lastGain > 0f)
        {
            _duckStartGain = _lastGain;
            _duckBlend = 1f;
        }

        _voiceRms = _pendingVoiceRms;
    }

    private float TargetGain(Ambient ambient)
    {
        if (!(_voiceRms > 0f) || !(_ambientRms > 1e-9f) || ambient == null) return 0f;

        var userGainDb = Math.Clamp(_context.Effects.AmbientCockpitNoiseGainDb, Ambient.MinUserGainDb, Ambient.MaxUserGainDb);
        if (!ambient.TryGetTargetGainDb(_station.AmbientReferenceDb, userGainDb, out var targetGainDb)) return 0f;

        // Normalize after ambientPreMic so station filtering does not change the
        // calibrated speech-to-ambient ratio.
        var targetRms = _voiceRms * Decibels.DecibelsToLinear(targetGainDb);
        return (float)(targetRms / _ambientRms);
    }

    private float Duck(float gain, TimeSpan duration)
    {
        if (!(_duckBlend > 0f)) return gain;

        var coefficient = 1d - Math.Exp(-duration / InitialReferenceDuck);
        _duckBlend += (float)(-_duckBlend * coefficient);
        if (_duckBlend < 0.005f) _duckBlend = 0f;

        return gain + (_duckStartGain - gain) * _duckBlend;
    }

    /// <summary>The gain starts at 1 and changes slowly: on silence, or the first moment is too loud.</summary>
    private void Prime(Span<float> silence)
    {
        for (var samples = AudioTime.OutputFormat.SampleRate / 10; samples > 0; samples -= silence.Length)
            _gain.Process(silence[..Math.Min(samples, silence.Length)]);
        _gainPrimed = true;
    }
}
