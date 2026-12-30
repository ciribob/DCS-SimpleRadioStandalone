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

        // An open canopy or door is brighter: the average difference in DCS.
        private const float OpenFilterFrequency = 1200f;
        private const float OpenFilterSlope = 0.5f;
        private const float OpenFilterGainDb = 10f;
        private const float OpenGain = 0.8f; // makes up for the loudness that the filter adds

        private readonly WaveFormat _waveFormat;
        private readonly GainEffect _gain = new();
        private readonly ProfileSettingsStore _profileStore;
        private readonly FiltersProvider _openFilter;
        private ISampleProvider _sound; // null if there is none
        private double _soundRms;
        private string _currentType;
        private double _effectGainLinear = 1.0;
        private float _voiceReferenceRms = DefaultVoiceReferenceRms;
        private bool _gainPrimed;
        private bool _disposed;

        public AmbientProvider(WaveFormat waveFormat)
        {
            _waveFormat = waveFormat;
            _gain.Configure(waveFormat);

            var highShelf = NAudio.Dsp.BiQuadFilter.HighShelf(
                waveFormat.SampleRate, OpenFilterFrequency, OpenFilterSlope, OpenFilterGainDb);
            _openFilter = new FiltersProvider { Filters = [new Dsp.BiQuadFilter { Filter = highShelf }], Mix = 0f };
            _openFilter.Configure(waveFormat);

            _profileStore = GlobalSettingsStore.Instance.ProfileSettingsStore;
            _profileStore.OnSettingChanged += OnProfileSettingChanged;
            OnProfileSettingChanged(_profileStore, new(
                ProfileSettingsKeys.AmbientCockpitNoiseEffectVolume,
                _profileStore.GetClientSettingFloat(ProfileSettingsKeys.AmbientCockpitNoiseEffectVolume)));
        }

        public WaveFormat WaveFormat => _waveFormat;

        /// <summary>
        /// Fills <paramref name="destination"/> with the cockpit sound scaled relative to
        /// <paramref name="voiceReferenceRms"/>. The sound of an open canopy or door is brighter.
        /// </summary>
        public void Render(Ambient ambient, float voiceReferenceRms, Span<float> destination)
        {
            if (destination.IsEmpty)
                return;

            destination.Clear();

            var desiredType = ambient?.abType;
            if (desiredType != _currentType)
                LoadAmbient(desiredType);

            if (_sound == null)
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

            var volume = IsEngineOn(ambient) ? ambient.vol : 0f;
            var linearGain = 0f;
            if (_voiceReferenceRms > 0f && volume > 0f && _effectGainLinear > 0d && float.IsFinite(volume))
            {
                // ambient.vol is the ambient RMS as a fraction of the voice RMS.
                var targetAmbientRms = _voiceReferenceRms * volume * _effectGainLinear;
                if (_soundRms > 1e-9)
                    linearGain = (float)(targetAmbientRms / _soundRms);
            }

            var isOpen = IsOpen(ambient);
            if (isOpen) linearGain *= OpenGain;

            // Nothing to hear, and the fade out was in the last call.
            if (linearGain == 0f && _gain.LinearGain == 0f)
                return;

            _gain.LinearGain = linearGain;
            _openFilter.Mix = isOpen ? 1f : 0f;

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

            var read = _sound.Read(destination);
            _openFilter.Process(destination.Slice(0, read));
            _gain.Process(destination.Slice(0, read));
        }

        // Older versions only send the volume: 0 with the engine off, up to 0.2 with the canopy or door closed,
        // and 0.3 or more with it open.
        private static bool IsEngineOn(Ambient ambient) => ambient.engineOn ?? ambient.vol > 0f;
        private static bool IsOpen(Ambient ambient) => ambient.open ?? ambient.vol > 0.25f;

        private void LoadAmbient(string desiredType)
        {
            _currentType = desiredType;
            _sound = null;
            if (string.IsNullOrEmpty(desiredType))
                return;

            var model = CachedAudioEffectProvider.Instance.GetCockpitSoundModel(desiredType);
            if (model != null)
            {
                _sound = model.ToSampleProvider(_waveFormat.SampleRate);
                _soundRms = 1d;
                return;
            }

            // No model of this cockpit, so its recording is repeated.
            var recording = CachedAudioEffectProvider.Instance.GetAmbientEffect(desiredType);
            if (recording.Loaded)
            {
                _sound = new CachedEffectProvider { Effect = recording };
                _soundRms = VolumeConversionHelper.DecibelsToLinear(recording.RMS);
            }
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
