using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Effects;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Effects;
using NAudio.Utils;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;
using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{
    // #TODO: ISampleProvider?
    public sealed class ClientTransmissionPipelineProvider : IDisposable
    {
        public ClientTransmissionPipelineProvider()
        {
            LoadTones();

            var profileStore = GlobalSettingsStore.Instance.ProfileSettingsStore;
            profileStore.OnSettingChanged += OnProfileSettingChanged;

            // Apply initial settings.
            var toggleSettings = new[] {
                ProfileSettingsKeys.PerRadioModelEffects
                , ProfileSettingsKeys.RadioEncryptionEffects
                , ProfileSettingsKeys.RadioEffectsClipping
                , ProfileSettingsKeys.RadioBackgroundNoiseEffect
                , ProfileSettingsKeys.NATOTone
                , ProfileSettingsKeys.HAVEQUICKTone
            };

            foreach (var toggleKey in toggleSettings)
            {
                OnProfileSettingChanged(profileStore, new(toggleKey, profileStore.GetClientSettingBool(toggleKey)));
            }

            var floatSettings = new[]
            {
                ProfileSettingsKeys.RadioEffectsRatio, ProfileSettingsKeys.NATOToneVolume, ProfileSettingsKeys.HQToneVolume
            };

            foreach (var floatKey in floatSettings)
            {
                OnProfileSettingChanged(profileStore, new(floatKey, profileStore.GetClientSettingFloat(floatKey)));
            }
        }

        public void Process(TransmissionFrame frame)
        {
            // descriptor here is only used for the settings - audioOut has the audio we want to process.
            if (frame.Receiver.NoAudioEffects)
                return;

            var audioOut = frame.Audio.Span;
            // Dry/original provider
            using var dryBuffer = new PooledArray<float>(audioOut.Length);
            audioOut.CopyTo(dryBuffer.Span);
            ISampleProvider provider = new TransmissionProvider(dryBuffer.Memory);


            TxRadioModel radioModel = null;

            // Always run so we keep the effects chain warm.
            if (IsIntercomLike(frame.Receiver.Modulation))
            {
                if (!TxRadioModels.TryGetValue("intercom", out radioModel))
                {
                    radioModel = RadioModelFactory.Instance.LoadTxOrDefaultIntercom("intercom");
                    TxRadioModels.Add("intercom", radioModel);
                }
            }
            else
            {
                radioModel = GetRadioModel(frame);
                provider = BuildRadioEffectsChain(provider, radioModel, frame.Receiver);
                
            }
            
            if (radioModel != null)
            {
                radioModel.TxEffectProvider.Bypass = RadioEffectsRatio == 0;
                radioModel.TxEffectProvider.Mix = RadioEffectsRatio;
            }

            // Apply the transmission model.
            using var wetBuffer = new PooledArray<float>(dryBuffer.Length);
            var samplesRead = provider.Read(wetBuffer.Span);
            radioModel?.TxEffectProvider.Process(wetBuffer.Span.Slice(0, samplesRead));

            // Now finalize.
            ISampleProvider wetProvider = new TransmissionProvider(wetBuffer.Memory);

            wetProvider = new ClippingProvider(wetProvider, -1, 1);
            // Mix dry and wet, and apply volume on the end result.
            var mixer = new VolumeSampleProvider(wetProvider)
            {
                Volume = frame.Receiver.Volume
            };


            using var mixerBuffer = new PooledArray<float>(wetBuffer.Length);
            try
            {
                samplesRead = mixer.Read(mixerBuffer.Span);
                mixerBuffer.Span.Slice(0, samplesRead).CopyTo(audioOut);
            }
            catch(Exception e)
            {
                Logger.Error(e, "Failed to process client audio: ");
                // Something borked - reset for the next packet(s).
                TxRadioModels.Clear();
            }
        }

        private static bool IsIntercomLike(Modulation modulation)
        {
            return modulation == Modulation.MIDS
                    || modulation == Modulation.SATCOM
                    || modulation == Modulation.INTERCOM;
        }

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private ISampleProvider BuildRadioEffectsChain(ISampleProvider voiceProvider, TxRadioModel radioModel, ClientAudioReceiver descriptor)
        {
            if (ClippingEnabled)
            {
                voiceProvider = new ClippingProvider(voiceProvider, RadioFilter.CLIPPING_MIN, RadioFilter.CLIPPING_MAX);
            }

            if (BackgroundNoiseEffect)
            {
                voiceProvider = BuildBackgroundNoiseEffect(voiceProvider, radioModel, descriptor);
            }
            return voiceProvider;
        }

        private ISampleProvider BuildBackgroundNoiseEffect(ISampleProvider voiceProvider, TxRadioModel radioModel, ClientAudioReceiver descriptor)
        {
            // Frequency at which we switch between HF noise (very grainy/rain sounding) vs white noise.
            var hfNoiseFrequencyCutoff = 25e6;
            var isHFNoise = descriptor.Frequency <= hfNoiseFrequencyCutoff;
            var backgroundEffectsProvider = new MixingSampleProvider(voiceProvider.WaveFormat);
            // Noise, initial power depends on frequency band.
            // HF very susceptible (higher base), V/UHF not as much.
            // We can do a rough estimation applying a log-based rule.
            // Rough figures for attenuation:
            // 1-30 (HF): 0-17 dB
            // 30-100: 17-23 dB
            // 100-200 (VHF): 23-26 dB
            // 200-400 (UHF): 26-29 dB
            var noiseGainDB = -Math.Log(descriptor.Frequency / 1e6) * 10 / 2;

            // Apply user defined noise attenuation/gain
            noiseGainDB += isHFNoise ? HFNoiseGainOffsetDB : NoiseGainOffsetDB;
            // Apply radio model noise attenuation/gain.
            //noiseGainDB += radioModel.NoiseGain;

            var noiseGeneratorGainDB = !isHFNoise ? noiseGainDB : -60f;

            // #TODO: noise type should be part of the radio preset really.
            // Tube/HF noise (red/pink) vs transistor (white/AGWN)
            ISampleProvider noiseProvider = null;
            if (descriptor.Frequency > hfNoiseFrequencyCutoff)
            {
                noiseProvider = new EffectSampleProvider(new GaussianWhiteNoise(), new NAudio.Effects.GainEffect()
                {
                    GainDb = (float)noiseGeneratorGainDB
                });
            }
            else
            {
                noiseProvider = new SignalGenerator(voiceProvider.WaveFormat.SampleRate, voiceProvider.WaveFormat.Channels)
                {
                    Type = SignalGeneratorType.Pink,
                    Gain = (float)Decibels.DecibelsToLinear(noiseGeneratorGainDB),
                };
            }

            noiseProvider = new EffectSampleProvider(noiseProvider, new FiltersProvider()
            {
                Filters = new Dsp.IFilter[] { Dsp.FirstOrderFilter.LowPass(voiceProvider.WaveFormat.SampleRate, 800) },
            });

            if (descriptor.Frequency <= hfNoiseFrequencyCutoff)
            {
                TxRadioModel hfNoise = null;
                if(!TxRadioModels.TryGetValue("hfnoise", out hfNoise))
                {
                    hfNoise = RadioModelFactory.Instance.LoadTxRadio("hfnoise");
                    TxRadioModels.Add("hfnoise", hfNoise);
                }

                if (hfNoise != null)
                {
                    noiseProvider = new EffectSampleProvider(noiseProvider, BuildRadioPipeline(hfNoise, descriptor));
                }

                noiseProvider = new VolumeSampleProvider(noiseProvider)
                {
                    Volume = (float)Decibels.DecibelsToLinear(noiseGainDB)
                };
            }

            backgroundEffectsProvider.AddMixerInput(noiseProvider);

            var tone = GetToneProvider(descriptor.Modulation);
            if (tone != null && tone.Active)
            {
                backgroundEffectsProvider.AddMixerInput(tone);
            }

            // #TODO: Mix in ambient

#if false // Mains hum @ 400Hz (aviation standard)
                fxMixer.AddMixerInput(new SignalGenerator(voiceProvider.WaveFormat.SampleRate, 1)
                {
                    Type = SignalGeneratorType.SawTooth,
                    Frequency = 400,
                    Gain = (float)Decibels.DecibelsToLinear(-60),
                });
#endif
            backgroundEffectsProvider.AddMixerInput(voiceProvider);
            return backgroundEffectsProvider;
        }

        private RadioEffect BuildRadioPipeline(TxRadioModel radioModel, ClientAudioReceiver details)
        {
            radioModel.TxEffectProvider.Encryption = RadioEncryptionEffect && (details.Modulation == Modulation.MIDS || details.Encryption > 0);
            return radioModel.TxEffectProvider;
        }

        private VolumeCachedEffectProvider GetToneProvider(Modulation modulation)
        {
            switch (modulation)
            {
                case Modulation.FM:
                case Modulation.SINCGARS:
                    return ToneProviders[CachedAudioEffect.AudioEffectTypes.NATO_TONE];

                case Modulation.HAVEQUICK:
                    return ToneProviders[CachedAudioEffect.AudioEffectTypes.HAVEQUICK_TONE];
            }

            return null;
        }

        private TxRadioModel GetRadioModel(TransmissionFrame frame)
        {

            SRClientBase sender = null;
            var guid = frame.Guid;
            if (guid == Guid.Empty)
            {
                guid = frame.OriginalClientGuid;
            }

            var candidateModel = string.Empty;
            if (PerRadioModelEffect && guid != Guid.Empty && ConnectedClientsSingleton.Instance.Clients.TryGetValue(guid, out sender))
            {
                if (sender != null && sender.RadioInfo != null && sender.RadioInfo.radios != null)
                {
                    // Try to find which radio the transmission is coming from.
                    // "best match".
                    // #FIXME this doesn't discriminate if multiple radios are set to the same frequency
                    var candidate = Array.Find(sender.RadioInfo.radios, radio => radio.modulation == frame.Receiver.Modulation && RadioBase.FreqCloseEnough(frame.Receiver.Frequency, radio.freq));

                    if (candidate != null)
                    {
                        candidateModel = candidate.Model;
                    }
                }
            }

            if (!TxRadioModels.TryGetValue(candidateModel, out var radioModel))
            {
                radioModel = RadioModelFactory.Instance.LoadTxOrDefaultRadio(candidateModel);
                TxRadioModels.Add(candidateModel, radioModel);
            }

            return radioModel;
        }

        private void OnProfileSettingChanged(object store, ProfileSettingsStore.SettingChangedEventArgs e)
        {
            switch (e.Key)
            {
                case ProfileSettingsKeys.PerRadioModelEffects:
                    PerRadioModelEffect = (bool)e.Value;
                    break;

                case ProfileSettingsKeys.RadioEffectsRatio:
                    RadioEffectsRatio = Math.Clamp((float)e.Value, 0f, 1f);
                    break;

                case ProfileSettingsKeys.RadioEncryptionEffects:
                    RadioEncryptionEffect = (bool)e.Value;
                    break;
                case ProfileSettingsKeys.RadioEffectsClipping:
                    clippingEnabled = (bool)e.Value;
                    break;
                case ProfileSettingsKeys.RadioBackgroundNoiseEffect:
                    BackgroundNoiseEffect = (bool)e.Value;
                    break;
                case ProfileSettingsKeys.NoiseGainDB:
                    NoiseGainOffsetDB = (float)e.Value;
                    break;
                case ProfileSettingsKeys.HFNoiseGainDB:
                    HFNoiseGainOffsetDB = (float)e.Value;
                    break;
                case ProfileSettingsKeys.NATOTone:
                    ToneProviders[CachedAudioEffect.AudioEffectTypes.NATO_TONE].Enabled = (bool)e.Value;
                    break;
                case ProfileSettingsKeys.NATOToneVolume:
                    ToneProviders[CachedAudioEffect.AudioEffectTypes.NATO_TONE].Volume = (float)e.Value;
                    break;
                case ProfileSettingsKeys.HAVEQUICKTone:
                    ToneProviders[CachedAudioEffect.AudioEffectTypes.HAVEQUICK_TONE].Enabled = (bool)e.Value;
                    break;
                case ProfileSettingsKeys.HQToneVolume:
                    ToneProviders[CachedAudioEffect.AudioEffectTypes.HAVEQUICK_TONE].Volume = (float)e.Value;
                    break;
            }
        }

        private bool PerRadioModelEffect { get; set; }
        private float RadioEffectsRatio { get; set; } = 1.0f;
        private bool RadioEncryptionEffect { get; set; }
        private bool BackgroundNoiseEffect { get; set; }

        private bool clippingEnabled = false;
        private bool disposedValue;

        private bool ClippingEnabled => RadioEffectsRatio > 0f && clippingEnabled;
        private float NoiseGainOffsetDB { get; set; } = 0f;
        private float HFNoiseGainOffsetDB { get; set; } = 0f;

        private IDictionary<string, TxRadioModel> TxRadioModels { get; } = new Dictionary<string, TxRadioModel>();
        private IReadOnlyDictionary<CachedAudioEffect.AudioEffectTypes, VolumeCachedEffectProvider> ToneProviders { get; set; }

        

        private void LoadTones()
        {
            var loadedTones = new Dictionary<CachedAudioEffect.AudioEffectTypes, VolumeCachedEffectProvider>();
            
            var effectProvider = CachedAudioEffectProvider.Instance;
            loadedTones.Add(CachedAudioEffect.AudioEffectTypes.NATO_TONE, new VolumeCachedEffectProvider(new CachedEffectProvider()
            {
                Effect = effectProvider.NATOTone
            }));
            loadedTones.Add(CachedAudioEffect.AudioEffectTypes.HAVEQUICK_TONE, new VolumeCachedEffectProvider(new CachedEffectProvider()
            {
                Effect = effectProvider.HAVEQUICKTone
            }));

            ToneProviders = loadedTones.ToFrozenDictionary();
        }

        private void Dispose(bool disposing)
        {
            if (!disposedValue)
            {
                if (disposing)
                {
                    GlobalSettingsStore.Instance.ProfileSettingsStore.OnSettingChanged -= OnProfileSettingChanged;
                }

                disposedValue = true;
            }
        }

        public void Dispose()
        {
            // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }
}
