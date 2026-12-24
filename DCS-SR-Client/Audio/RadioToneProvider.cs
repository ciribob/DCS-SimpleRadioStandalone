using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio
{
    internal class RadioToneProvider : IWaveProvider
    {
        private enum Tone
        {
            None = 0,
            Intercom,
            Standard,
            Encrypted,
            MIDS
        };
        private Tone _tone = Tone.None;


        private bool _startEffect;
        private bool _endEffect;
        private bool _midsTone;
        private bool _encryptionTone;
        private BufferedWaveProvider _buffer = new(Constants.OutputWaveFormat, TimeSpan.FromSeconds(1))
        {
            DiscardOnBufferOverflow = true,
            ReadFully = false
        };

        public WaveFormat WaveFormat => Constants.OutputWaveFormat;

        public RadioToneProvider()
        {
            var profileStore = GlobalSettingsStore.Instance.ProfileSettingsStore;


            IReadOnlyList<ProfileSettingsKeys> settingsToLoad = [ProfileSettingsKeys.RadioRxEffects_Start, ProfileSettingsKeys.RadioRxEffects_End, ProfileSettingsKeys.MIDSRadioEffect, ProfileSettingsKeys.RadioEncryptionEffects];
            foreach (var setting in settingsToLoad)
            {
                OnProfileSettingChanged(profileStore, new(setting, profileStore.GetClientSettingBool(setting)));
            }

            profileStore.OnSettingChanged += OnProfileSettingChanged;
        }

        public void Update(bool active, bool encrypted, Modulation modulation)
        {
            if (!active)
            {
                if (_tone != Tone.None)
                {
                    // Falling edge - queue end tone.
                    var endToneEffect = GetEndToneEffect(_tone);
                    _tone = Tone.None;
                    if (endToneEffect != null)
                    {
                        _buffer.AddSamples(MemoryMarshal.AsBytes(endToneEffect.AudioEffectFloat));
                    }
                }
            }
            else if (_tone == Tone.None)
            {
                // Cut short any pending tones on rising edge.
                _buffer.ClearBuffer();
                // Rising edge - start tone.
                // For now just get the first signal.
                _tone = GetStartToneType(encrypted, modulation);
                var startEffect = GetStartToneEffect(_tone);
                if (startEffect != null)
                {
                    _buffer.AddSamples(MemoryMarshal.AsBytes(startEffect.AudioEffectFloat));
                }
            }
        }

        public int Read(Span<byte> buffer)
        {
            return _buffer.Read(buffer);
        }

        private void OnProfileSettingChanged(object profileStore, ObservableSettingsStore<ProfileSettingsKeys>.SettingChangedEventArgs e)
        {
            switch (e.Key)
            {
                case ProfileSettingsKeys.RadioRxEffects_Start:
                    _startEffect = (bool)e.Value;
                    break;
                case ProfileSettingsKeys.RadioRxEffects_End:
                    _endEffect = (bool)e.Value;
                    break;
                case ProfileSettingsKeys.MIDSRadioEffect:
                    _midsTone = (bool)e.Value;
                    break;
                case ProfileSettingsKeys.RadioEncryptionEffects:
                    _encryptionTone = (bool)e.Value;
                    break;
            }
        }

        private CachedAudioEffect GetEndToneEffect(Tone tone)
        {
            if (!_endEffect)
            {
                return null;
            }

            switch (tone)
            {
                case Tone.Intercom:
                    return CachedAudioEffectProvider.Instance.SelectedIntercomTransmissionEndEffect;
                case Tone.MIDS:
                    return CachedAudioEffectProvider.Instance.MIDSEndTone;
                default:
                    return CachedAudioEffectProvider.Instance.SelectedRadioTransmissionEndEffect;
            }
        }

        private Tone GetStartToneType(bool encrypted, Modulation modulation)
        {
            if (encrypted)
            {
                return _encryptionTone ? Tone.Encrypted : Tone.Standard;
            }

            switch (modulation)
            {
                case Modulation.MIDS:
                    return _midsTone? Tone.MIDS : Tone.Standard;
                case Modulation.INTERCOM:
                    return Tone.Intercom;
                default:
                    return Tone.Standard;
            }
        }

        private CachedAudioEffect GetStartToneEffect(Tone tone)
        {
            if (!_startEffect)
            {
                return null;
            }

            switch (tone)
            {
                case Tone.Intercom:
                    return CachedAudioEffectProvider.Instance.SelectedIntercomTransmissionStartEffect;
                case Tone.MIDS:
                case Tone.None:
                    return null;
                case Tone.Encrypted:
                    return CachedAudioEffectProvider.Instance.KY58EncryptionEndTone;
                default:
                    return CachedAudioEffectProvider.Instance.SelectedRadioTransmissionStartEffect;
            }
        }
    }
}
