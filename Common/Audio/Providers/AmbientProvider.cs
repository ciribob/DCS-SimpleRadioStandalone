using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Cockpit;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Effects;
using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    /// <summary>
    /// Renders the sound of a cockpit relative to a supplied voice reference level. It is generated if the sender
    /// says what the engine does and there is a model of that cockpit. Otherwise it is a recording that repeats.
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
        private CachedEffectProvider _recording;
        private CockpitSoundGenerator _generator;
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
        /// Fills <paramref name="destination"/> with the cockpit sound scaled relative to
        /// <paramref name="voiceReferenceRms"/>. It is advanced even when muted.
        /// </summary>
        public void Render(Ambient ambient, float voiceReferenceRms, Span<float> destination)
        {
            if (destination.IsEmpty)
                return;

            destination.Clear();

            var desiredType = ambient?.abType;
            if (desiredType != _currentType)
                LoadAmbient(desiredType);

            // Older versions and unknown aircraft don't send an engine speed.
            var isGenerated = _generator != null && ambient?.rpm != null;
            if (!isGenerated && _recording is not { Active: true })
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
                var effectRmsLinear = isGenerated ? 1d : VolumeConversionHelper.DecibelsToLinear(_recording.Effect.RMS);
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

            if (isGenerated)
                _generator.Read(destination, CockpitState.Of(ambient));
            else
                _recording.Read(destination);

            _gain.Process(destination);
        }

        private void LoadAmbient(string desiredType)
        {
            if (!string.IsNullOrEmpty(desiredType))
            {
                _recording = new()
                {
                    Effect = CachedAudioEffectProvider.Instance.GetAmbientEffect(desiredType)
                };

                var model = CachedAudioEffectProvider.Instance.GetCockpitSoundModel(desiredType);
                _generator = model != null ? new CockpitSoundGenerator(model, _waveFormat.SampleRate) : null;
            }
            else
            {
                _recording = null;
                _generator = null;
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
