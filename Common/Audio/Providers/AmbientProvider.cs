using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Effects;
using NAudio.Utils;
using NAudio.Wave;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    public class AmbientProvider : ISampleProvider
    {
        private readonly GainEffect _gain = new();
        private CachedEffectProvider _cachedEffectProvider;

        private readonly SRClientBase _client;
        private string _currentType;
        private double _effectGainDb;

        public AmbientProvider(SRClientBase client)
        {
            _client = client;
            var profileStore = GlobalSettingsStore.Instance.ProfileSettingsStore;
            OnProfileSettingChanged(profileStore, new(ProfileSettingsKeys.AmbientCockpitNoiseEffectVolume, profileStore.GetClientSettingFloat(ProfileSettingsKeys.AmbientCockpitNoiseEffectVolume)));
            profileStore.OnSettingChanged += OnProfileSettingChanged;
        }

        public WaveFormat WaveFormat => _cachedEffectProvider?.WaveFormat;

        public int Read(Span<float> buffer)
        {
            var ambient = _client.RadioInfo?.ambient;
            
            var desiredType = ambient?.abType;
            if (desiredType != _currentType)
            {
                LoadAmbient(desiredType);
            }

            var currentProvider = _cachedEffectProvider;
            if (currentProvider == null || !currentProvider.Active)
            {
                return 0;
            }

            _gain.GainDb = (float)(VolumeConversionHelper.GetTargetdB(currentProvider.Effect.RMS, ambient.vol) + _effectGainDb);

            var read = currentProvider.Read(buffer);
            _gain.Process(buffer.Slice(0, read));

            return read;
        }

        private void LoadAmbient(string desiredType)
        {
            if (!string.IsNullOrEmpty(desiredType))
            {
                _cachedEffectProvider = new()
                {
                    Effect = CachedAudioEffectProvider.Instance.GetAmbientEffect(desiredType)
                };
                _gain.Configure(WaveFormat);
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
                    _effectGainDb = Decibels.LinearToDecibels(VolumeConversionHelper.ConvertRadioVolumeSlider((float)e.Value, true));
                    break;
            }
        }
    }
}
