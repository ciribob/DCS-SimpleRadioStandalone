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
        private readonly GlobalSettingsStore _globalSettings = GlobalSettingsStore.Instance;
        private readonly AutomaticGainControlEffect radioChainAgc = new()
        {
            // This AGC harmonises loudness across radio effect chains, not just voice.
            // VAD gating freezes gain on quiet or non-voice material, delaying the boost.
            UseVoiceDetection = false,
            AttackMs = 20f, // 20ms, pull down fast, like a gate closing.
            RmsWindowMs = (float)Constants.OutputAudioDuration.TotalMilliseconds,
        };
        private readonly LimiterEffect outputLimiter = new();

        public ClientTransmissionPipelineProvider()
        {
            LoadTones();

            outputLimiter.CeilingDb = -0.5f;
            outputLimiter.LookaheadMs = 1f;
            outputLimiter.Configure(Constants.OutputWaveFormat);
            radioChainAgc.Configure(Constants.OutputWaveFormat);

            _globalSettings.OnSettingChanged += OnGlobalSettingChanged;
            OnGlobalSettingChanged(_globalSettings, new(GlobalSettingsKeys.IncomingAudioAGC, _globalSettings.GetClientSettingBool(GlobalSettingsKeys.IncomingAudioAGC)));
            OnGlobalSettingChanged(_globalSettings, new(GlobalSettingsKeys.IncomingAudioAGCTarget, _globalSettings.GetClientSettingInt(GlobalSettingsKeys.IncomingAudioAGCTarget)));
            OnGlobalSettingChanged(_globalSettings, new(GlobalSettingsKeys.IncomingAudioAGCLevelMax, _globalSettings.GetClientSettingInt(GlobalSettingsKeys.IncomingAudioAGCLevelMax)));
            OnGlobalSettingChanged(_globalSettings, new(GlobalSettingsKeys.IncomingAudioAGCAttack, _globalSettings.GetClientSettingInt(GlobalSettingsKeys.IncomingAudioAGCAttack)));
            OnGlobalSettingChanged(_globalSettings, new(GlobalSettingsKeys.IncomingAudioAGCRelease, _globalSettings.GetClientSettingInt(GlobalSettingsKeys.IncomingAudioAGCRelease)));

            var profileStore = _globalSettings.ProfileSettingsStore;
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

        private void ApplyGainControl(Span<float> buffer)
        {
            radioChainAgc.Process(buffer);
            outputLimiter.Process(buffer);
        }

        public void Process(TransmissionFrame frame)
        {
            var audioOut = frame.Audio.Span;

            if (frame.Receiver.NoAudioEffects)
            {
                // Still apply normalization.
                try
                {
                    ApplyGainControl(audioOut);
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Failed to apply audio normalization");
                }
                return;
            }
            
            // Dry/original provider
            using var dryBuffer = new PooledArray<float>(audioOut.Length);
            audioOut.CopyTo(dryBuffer.Span);
            ISampleProvider provider = new TransmissionProvider(dryBuffer.Memory);


            TxRadioModel radioModel = null;
            RadioEffect txEffectProvider = null;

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
                txEffectProvider = BuildRadioPipeline(radioModel, frame.Receiver);
                txEffectProvider.Bypass = RadioEffectsRatio == 0;
                txEffectProvider.Mix = RadioEffectsRatio;
            }

            // Apply the transmission model.
            using var wetBuffer = new PooledArray<float>(dryBuffer.Length);
            var samplesRead = provider.Read(wetBuffer.Span);
            txEffectProvider?.Process(wetBuffer.Span.Slice(0, samplesRead));

            // Normalize the post-radio-model level and limit peaks before passing
            // the audio to the receiver/recording paths.
            var outputSpan = wetBuffer.Span.Slice(0, samplesRead);
            try
            {
                if (samplesRead > 0)
                {
                    ApplyGainControl(outputSpan);
                    outputSpan.CopyTo(audioOut);
                }

                if (samplesRead < audioOut.Length)
                {
                    audioOut.Slice(samplesRead).Clear();
                }
            }
            catch (Exception e)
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
            var backgroundEffectsProvider = new MixingSampleProvider(voiceProvider.WaveFormat);

            // #FIXME: Currently we treat the tone as part of the emitter chain.
            // It is certainly true for the NATO tone, not sure for HQ.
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

        private void OnGlobalSettingChanged(object store, GlobalSettingsStore.SettingChangedEventArgs e)
        {
            switch (e.Key)
            {
                case GlobalSettingsKeys.IncomingAudioAGC:
                    radioChainAgc.Bypass = !(bool)e.Value;
                    break;
                case GlobalSettingsKeys.IncomingAudioAGCTarget:
                    radioChainAgc.TargetDb = (int)e.Value;
                    break;
                case GlobalSettingsKeys.IncomingAudioAGCLevelMax:
                    radioChainAgc.MaxGainDb = (int)e.Value;
                    break;
                case GlobalSettingsKeys.IncomingAudioAGCAttack:
                    radioChainAgc.AttackMs = Math.Clamp((int)e.Value, 1, 200);
                    break;
                case GlobalSettingsKeys.IncomingAudioAGCRelease:
                    radioChainAgc.ReleaseMs = Math.Clamp((int)e.Value, 10, 500);
                    break;
            }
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
                    _globalSettings.OnSettingChanged -= OnGlobalSettingChanged;
                    _globalSettings.ProfileSettingsStore.OnSettingChanged -= OnProfileSettingChanged;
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
