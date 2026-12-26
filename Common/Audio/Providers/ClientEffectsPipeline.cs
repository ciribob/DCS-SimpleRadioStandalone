using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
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

        private float radioEffectRatio = 1.0f; // Default to 1.0 (full effect)
        private bool perRadioModelEffect;
        private bool clippingEnabled;

        private bool irlRadioRXInterference = false;
        private bool disposedValue;

        public ClientEffectsPipeline()
        {
            var profileSettings = GlobalSettingsStore.Instance.ProfileSettingsStore;
            profileSettings.OnSettingChanged += OnProfileSettingChanged;

            var toggleSettings = new[] { ProfileSettingsKeys.PerRadioModelEffects, ProfileSettingsKeys.RadioEffectsClipping };
            foreach (var toggleKey in toggleSettings)
            {
                OnProfileSettingChanged(profileSettings, new(toggleKey, profileSettings.GetClientSettingBool(toggleKey)));
            }

            OnProfileSettingChanged(profileSettings, new(ProfileSettingsKeys.RadioEffectsRatio, profileSettings.GetClientSettingFloat(ProfileSettingsKeys.RadioEffectsRatio)));

            var serverSettings = SyncedServerSettings.Instance;
            serverSettings.OnSettingChanged += OnServerSettingChanged;
            OnServerSettingChanged(serverSettings, new(ServerSettingsKeys.IRL_RADIO_RX_INTERFERENCE, serverSettings.GetSettingAsBool(ServerSettingsKeys.IRL_RADIO_RX_INTERFERENCE)));
            
        }

        private void OnProfileSettingChanged(object store, ProfileSettingsStore.SettingChangedEventArgs e)
        {
            switch (e.Key)
            {
                case ProfileSettingsKeys.PerRadioModelEffects:
                    perRadioModelEffect = (bool)e.Value;
                    break;
                case ProfileSettingsKeys.RadioEffectsClipping:
                    clippingEnabled = (bool)e.Value;
                    break;
                case ProfileSettingsKeys.RadioEffectsRatio:
                    radioEffectRatio = Math.Clamp((float)e.Value, 0f, 1f);
                    break;
            }
        }

        private void OnServerSettingChanged(object store, SyncedServerSettings.SettingChangedEventArgs e)
        {
            switch (e.Key)
            {
                case ServerSettingsKeys.IRL_RADIO_RX_INTERFERENCE:
                    irlRadioRXInterference = Convert.ToBoolean(e.Value);
                    break;
            }
        }

        private IDictionary<string, RxRadioModel> RxRadioModels { get; } = new Dictionary<string, RxRadioModel>();

        public int ProcessSegments(Span<float> audioOut, IReadOnlyList<TransmissionFrame> segments, string modelName = null)
        {
            using var drySourceBuffer = new PooledArray<float>(audioOut.Length);
            var drySpan = drySourceBuffer.Span;
            drySpan.Clear();

            TransmissionFrame capturedFMSegment = null;
            foreach (var segment in segments)
            {
                if (irlRadioRXInterference && !segment.Receiver.NoAudioEffects && segment.Receiver.Modulation == Modulation.FM)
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
            var desiredName = perRadioModelEffect && modelName != null ? modelName : string.Empty;
            if (!RxRadioModels.TryGetValue(desiredName, out var radioModel))
            {
                radioModel = RadioModelFactory.Instance.LoadRxOrDefaultIntercom(desiredName);
                RxRadioModels.Add(desiredName, radioModel);
            }


            radioModel.RxEffectProvider.Bypass = radioEffectRatio == 0;
            radioModel.RxEffectProvider.Mix = radioEffectRatio;

            // Apply the effect pre-clipping.
            radioModel.RxEffectProvider.Process(drySpan);

            // Wrap with ClippingProvider if needed
            ISampleProvider finalProvider = new TransmissionProvider(drySourceBuffer.Memory);
            if (clippingEnabled && radioEffectRatio > 0f)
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