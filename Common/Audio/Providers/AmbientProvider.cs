using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Effects;
using NAudio.Utils;
using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    /// <summary>
    /// Renders an ambient cockpit loop relative to a supplied voice reference level.
    /// </summary>
    public sealed class AmbientProvider : IDisposable
    {
        // Typical decoded voice RMS (-22 dBFS). Used so ambient is audible from
        // the first frames before enough speech has been measured to track.
        private static readonly float DefaultVoiceReferenceRms =
            (float)Decibels.DecibelsToLinear(-22d);
        // The voice tracker attacks quickly (20 ms) to follow syllables. Ambient gain
        // follows a slower reference so it tracks phrase loudness without pumping.
        private const float ReferenceAttackSeconds = 0.25f;
        private const float ReferenceReleaseSeconds = 1.0f;

        private readonly WaveFormat _waveFormat;
        private readonly double _normalizedAmbientOffset;
        private readonly GainEffect _gain = new();
        private readonly ProfileSettingsStore _profileStore;
        private CachedEffectProvider _cachedEffectProvider;
        private StationModel _station;
        private IAudioEffect _ambientPreMic;
        private string _currentType;
        private double _effectGainLinear = 1.0;
        private float _smoothedVoiceReferenceRms = DefaultVoiceReferenceRms;
        private float _processedAmbientRmsLinear;
        private bool _gainPrimed;
        private bool _disposed;

        public AmbientProvider(WaveFormat waveFormat, double normalizedAmbientOffset)
        {
            if (!double.IsFinite(normalizedAmbientOffset) ||
                normalizedAmbientOffset < 0d ||
                normalizedAmbientOffset >= 1d)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(normalizedAmbientOffset),
                    normalizedAmbientOffset,
                    "Ambient offset must be normalized to the range [0, 1).");
            }

            _waveFormat = waveFormat;
            _normalizedAmbientOffset = normalizedAmbientOffset;
            _gain.Configure(waveFormat);

            _profileStore = GlobalSettingsStore.Instance.ProfileSettingsStore;
            _profileStore.OnSettingChanged += OnProfileSettingChanged;
            OnProfileSettingChanged(_profileStore, new(
                ProfileSettingsKeys.AmbientCockpitNoiseEffectVolume,
                _profileStore.GetClientSettingFloat(ProfileSettingsKeys.AmbientCockpitNoiseEffectVolume)));
        }

        public WaveFormat WaveFormat => _waveFormat;

        /// <summary>
        /// Fills <paramref name="destination"/> with the station's ambient loop scaled
        /// relative to <paramref name="voiceReferenceRms"/>. The loop is advanced even
        /// when muted.
        /// </summary>
        public void Render(StationModel station, Ambient ambient, float voiceReferenceRms, Span<float> destination)
        {
            if (destination.IsEmpty)
                return;

            destination.Clear();

            var stationChanged = !ReferenceEquals(_station, station);
            if (stationChanged)
            {
                _station = station;
                _ambientPreMic = station?.CreateAmbientPreMicEffect();
            }

            var desiredType = station?.AmbientTrack;
            var trackChanged = desiredType != _currentType;
            if (trackChanged)
                LoadAmbient(desiredType);

            var currentProvider = _cachedEffectProvider;
            if (currentProvider == null || !currentProvider.Active)
            {
                _processedAmbientRmsLinear = 0f;
                return;
            }

            if (stationChanged || trackChanged)
                UpdateProcessedAmbientRms(currentProvider);

            if (voiceReferenceRms > 0f && float.IsFinite(voiceReferenceRms))
            {
                var frameSeconds = destination.Length / (double)_waveFormat.SampleRate;
                var timeConstant = voiceReferenceRms > _smoothedVoiceReferenceRms
                    ? ReferenceAttackSeconds
                    : ReferenceReleaseSeconds;
                var coefficient = 1d - Math.Exp(-frameSeconds / timeConstant);
                _smoothedVoiceReferenceRms += (float)((voiceReferenceRms - _smoothedVoiceReferenceRms) * coefficient);
            }

            var linearGain = 0f;
            var userGainDb = _effectGainLinear > 0d
                ? (float)Decibels.LinearToDecibels(_effectGainLinear)
                : float.NaN;
            if (_smoothedVoiceReferenceRms > 0f &&
                _processedAmbientRmsLinear > 1e-9f &&
                ambient != null &&
                ambient.TryGetTargetGainDb(
                    _station?.AmbientReferenceDb ?? StationModel.DefaultAmbientReferenceDb,
                    userGainDb,
                    out var targetGainDb))
            {
                // Normalize after ambientPreMic so station filtering does not change the
                // calibrated speech-to-ambient ratio.
                var targetAmbientRms = _smoothedVoiceReferenceRms *
                    Decibels.DecibelsToLinear(targetGainDb);
                linearGain = (float)(targetAmbientRms / _processedAmbientRmsLinear);
            }

            _gain.LinearGain = linearGain;

            if (!_gainPrimed)
            {
                // GainEffect starts from unity and smooths parameter changes. Let it settle
                // on the first target over silence before the first audible frame.
                var warmupSamples = Math.Max(1, _waveFormat.SampleRate / 10);
                while (warmupSamples > 0)
                {
                    var count = Math.Min(warmupSamples, destination.Length);
                    _gain.Process(destination.Slice(0, count));
                    warmupSamples -= count;
                }

                _gainPrimed = true;
            }

            var read = currentProvider.Read(destination);
            _ambientPreMic?.Process(destination.Slice(0, read));
            _gain.Process(destination.Slice(0, read));
        }

        private void UpdateProcessedAmbientRms(CachedEffectProvider currentProvider)
        {
            _processedAmbientRmsLinear = 0f;
            var source = currentProvider.Effect.AudioEffectFloat;
            if (source == null || source.Length == 0)
                return;

            if (_ambientPreMic == null)
            {
                _processedAmbientRmsLinear =
                    (float)Decibels.DecibelsToLinear(currentProvider.Effect.RMS);
                return;
            }

            // Measure one steady-state loop pass through a separate pre-mic instance so
            // live playback state is untouched.
            using var scratch = new PooledArray<float>(source.Length);
            var measureEffect = _station.CreateAmbientPreMicEffect();
            source.AsSpan().CopyTo(scratch.Span);
            measureEffect.Process(scratch.Span);
            source.AsSpan().CopyTo(scratch.Span);
            measureEffect.Process(scratch.Span);

            var rmsDb = VolumeConversionHelper.CalculateRMS(scratch.Span);
            _processedAmbientRmsLinear = rmsDb <= -96.5
                ? 0f
                : (float)Decibels.DecibelsToLinear(rmsDb);
        }

        private void LoadAmbient(string desiredType)
        {
            if (!string.IsNullOrEmpty(desiredType))
            {
                _cachedEffectProvider = new()
                {
                    Effect = CachedAudioEffectProvider.Instance.GetAmbientEffect(desiredType)
                };
            }
            else
            {
                _cachedEffectProvider = null;
            }

            var trackLength = _cachedEffectProvider?.Effect?.AudioEffectFloat?.Length ?? 0;
            if (trackLength > 0)
                _cachedEffectProvider.Seek((int)(_normalizedAmbientOffset * trackLength));

            _currentType = desiredType;
        }

        private void OnProfileSettingChanged(object profileStore, ProfileSettingsStore.SettingChangedEventArgs e)
        {
            switch (e.Key)
            {
                case ProfileSettingsKeys.AmbientCockpitNoiseEffectVolume:
                    _effectGainLinear = VolumeConversionHelper.ConvertRadioVolumeSlider((float)e.Value, true);
                    break;
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _profileStore.OnSettingChanged -= OnProfileSettingChanged;
            _disposed = true;
        }
    }
}
