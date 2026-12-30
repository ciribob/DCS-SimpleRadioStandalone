using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Effects;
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
            (float)VolumeConversionHelper.DecibelsToLinear(-22d);
        private const float ReferenceAttackSeconds = 0.25f;
        private const float ReferenceReleaseSeconds = 1.0f;

        private readonly WaveFormat _waveFormat;
        private readonly GainEffect _gain = new();
        private readonly ProfileSettingsStore _profileStore;
        private CachedEffectProvider _cachedEffectProvider;
        private StationModel _station;
        private IAudioEffect _ambientPreMic;
        private string _currentType;
        private double _effectGainLinear = 1.0;
        private float _voiceReferenceRms = DefaultVoiceReferenceRms;
        private bool _gainPrimed;
        private bool _disposed;

        public AmbientProvider(WaveFormat waveFormat)
        {
            _waveFormat = waveFormat;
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

            if (!ReferenceEquals(_station, station))
            {
                _station = station;
                _ambientPreMic = station?.CreateAmbientPreMicEffect();
            }

            var desiredType = station?.AmbientTrack;
            if (desiredType != _currentType)
                LoadAmbient(desiredType);

            var currentProvider = _cachedEffectProvider;
            if (currentProvider == null || !currentProvider.Active)
                return;

            if (voiceReferenceRms > 0f && float.IsFinite(voiceReferenceRms))
            {
                var frameSeconds = destination.Length / (double)_waveFormat.SampleRate;
                var timeConstant = voiceReferenceRms > _voiceReferenceRms
                    ? ReferenceAttackSeconds
                    : ReferenceReleaseSeconds;
                var coefficient = 1d - Math.Exp(-frameSeconds / timeConstant);
                _voiceReferenceRms += (float)((voiceReferenceRms - _voiceReferenceRms) * coefficient);
            }

            var volume = ambient?.vol ?? 0f;
            var linearGain = 0f;
            if (_voiceReferenceRms > 0f && volume > 0f && _effectGainLinear > 0d && float.IsFinite(volume))
            {
                // ambient.vol is the ambient RMS as a fraction of the voice RMS.
                var targetAmbientRms = _voiceReferenceRms * volume * _effectGainLinear;
                var effectRmsLinear = VolumeConversionHelper.DecibelsToLinear(currentProvider.Effect.RMS);
                if (effectRmsLinear > 1e-9)
                    linearGain = (float)(targetAmbientRms / effectRmsLinear);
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
            _gain.Process(destination.Slice(0, read));
            _ambientPreMic?.Process(destination.Slice(0, read));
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
