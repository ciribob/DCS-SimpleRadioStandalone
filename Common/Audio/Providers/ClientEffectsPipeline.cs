using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using NAudio.Utils;
using NAudio.Wave;
using NLog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics.Tensors;


namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers
{

    public sealed class ClientEffectsPipeline : IDisposable
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();


        private sealed record ProfileSettings(
            float RadioEffectRatio,
            bool PerRadioModelEffect,
            bool ClippingEnabled,
            bool RadioEncryptionEffects,
            float NoiseGainDb)
        {
            public static ProfileSettings Load(ProfileSettingsStore store) => new(
                Math.Clamp(store.GetClientSettingFloat(ProfileSettingsKeys.RadioEffectsRatio), 0f, 1f),
                store.GetClientSettingBool(ProfileSettingsKeys.PerRadioModelEffects),
                store.GetClientSettingBool(ProfileSettingsKeys.RadioEffectsClipping),
                store.GetClientSettingBool(ProfileSettingsKeys.RadioEncryptionEffects),
                store.GetClientSettingFloat(ProfileSettingsKeys.NoiseGainDB));
        }

        private sealed record ServerSettings(bool IrlRadioRxInterference)
        {
            public static ServerSettings Load(SyncedServerSettings store) => new(
                store.GetSettingAsBool(ServerSettingsKeys.IRL_RADIO_RX_INTERFERENCE));
        }

        private ProfileSettings profileSettings;
        private ServerSettings serverSettings;
        private bool disposedValue;

        public ClientEffectsPipeline()
        {

            var profileStore = GlobalSettingsStore.Instance.ProfileSettingsStore;
            profileStore.OnSettingChanged += OnProfileSettingChanged;
            profileSettings = ProfileSettings.Load(profileStore);

            var serverStore = SyncedServerSettings.Instance;
            serverStore.OnSettingChanged += OnServerSettingChanged;
            serverSettings = ServerSettings.Load(serverStore);
            
        }

        private void OnProfileSettingChanged(object store, ProfileSettingsStore.SettingChangedEventArgs e)
        {
            profileSettings = e.Key switch
            {
                ProfileSettingsKeys.PerRadioModelEffects => profileSettings with { PerRadioModelEffect = (bool)e.Value },
                ProfileSettingsKeys.RadioEffectsClipping => profileSettings with { ClippingEnabled = (bool)e.Value },
                ProfileSettingsKeys.RadioEffectsRatio => profileSettings with { RadioEffectRatio = Math.Clamp((float)e.Value, 0f, 1f) },
                ProfileSettingsKeys.NoiseGainDB => profileSettings with {  NoiseGainDb = (float)e.Value },
                _ => profileSettings
            };
        }

        private void OnServerSettingChanged(object store, SyncedServerSettings.SettingChangedEventArgs e)
        {
            serverSettings = e.Key switch
            {
                ServerSettingsKeys.IRL_RADIO_RX_INTERFERENCE => serverSettings with { IrlRadioRxInterference = Convert.ToBoolean(e.Value) },
                _ => serverSettings
            };
        }

        private IDictionary<string, RxRadioModel> RxRadioModels { get; } = new Dictionary<string, RxRadioModel>();

        public int ProcessSegments(Span<float> audioOut, IReadOnlyList<TransmissionFrame> segments, ReadOnlySpan<float> noise, string modelName = null)
        {
            using var drySourceBuffer = new PooledArray<float>(audioOut.Length);
            var drySpan = drySourceBuffer.Span;
            drySpan.Clear();

            TransmissionFrame capturedFMSegment = null;
            foreach (var segment in segments)
            {
                if (serverSettings.IrlRadioRxInterference && !segment.Receiver.NoAudioEffects && segment.Receiver.Modulation == Modulation.FM)
                {
                    // FM Capture effect: sort out the segments and try to see if we latched
                    if (capturedFMSegment == null || capturedFMSegment.Receiver.ReceivingPower < segment.Receiver.ReceivingPower)
                    {
                        capturedFMSegment = segment;
                    }
                }
                else
                {
                    // Everything, just mix.
                    // Accumulate in destination buffer.
                    Mix(drySpan, segment.Audio.Span);
                }
            }

            if (capturedFMSegment != null)
            {
                // Use the last one (highest power).
                Mix(drySpan, capturedFMSegment.Audio.Span);
            }

            //Get desire RadioModel
            var desiredName = profileSettings.PerRadioModelEffect && modelName != null ? modelName : string.Empty;
            if (!RxRadioModels.TryGetValue(desiredName, out var radioModel))
            {
                radioModel = RadioModelFactory.Instance.LoadRxOrDefaultIntercom(desiredName);
                RxRadioModels.Add(desiredName, radioModel);
            }

            // Need to apply noise reduction.
            // For this, we need to correctly route the signals and the noise separately.
            // Then we can get the highest RMS, and compute the amount of noise reduction from there.
            // Not perfect, should be good enough in most instances.
            var noiseGainDb = radioModel.NoiseGain + profileSettings.NoiseGainDb;


            using (var adjustedNoise = new PooledArray<float>(noise.Length))
            {
                TensorPrimitives.Multiply(noise, (float)Decibels.DecibelsToLinear(noiseGainDb), adjustedNoise.Span);
                Mix(drySpan, adjustedNoise.Span);
            }

            radioModel.RxEffectProvider.Bypass = profileSettings.RadioEffectRatio == 0;
            radioModel.RxEffectProvider.Mix = profileSettings.RadioEffectRatio;

            // Apply the effect pre-clipping.
            radioModel.RxEffectProvider.Process(drySpan);

            // Wrap with ClippingProvider if needed
            ISampleProvider finalProvider = new TransmissionProvider(drySourceBuffer.Memory);
            if (profileSettings.ClippingEnabled && profileSettings.RadioEffectRatio > 0f)
                finalProvider = new ClippingProvider(finalProvider, -1f, 1f);

            int samplesRead = 0;
            try
            {
                samplesRead = finalProvider.Read(audioOut);
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to process segments: ");
                // Something borked - reset for the next packet(s).
                RxRadioModels.Clear();
            }
            
            return samplesRead;
        }

        internal void Mix(Span<float> target, ReadOnlySpan<float> source)
        {
            TensorPrimitives.Add(source, target.Slice(0, source.Length), target);
        }

        private void Dispose(bool disposing)
        {
            if (!disposedValue)
            {
                if (disposing)
                {
                    GlobalSettingsStore.Instance.ProfileSettingsStore.OnSettingChanged -= OnProfileSettingChanged;
                    SyncedServerSettings.Instance.OnSettingChanged -= OnServerSettingChanged;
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