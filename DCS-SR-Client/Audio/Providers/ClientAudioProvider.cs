using System;
using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Dsp;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using System.Numerics.Tensors;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using NAudio.Effects;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Providers;

public sealed class ClientAudioProvider : AudioProvider, IDisposable
{
    private readonly Random _random = new();

    //progress per radio
    private readonly ClientTransmissionPipelineProvider[] RadioProcessors = new ClientTransmissionPipelineProvider[Constants.MAX_RADIOS];

    private readonly JitterBufferProviderInterface jitter;
    private readonly AmbientProvider ambientProvider;
    private readonly AudioLevelTracker voiceLevelTracker;

    private readonly Func<int, ITransmissionFrameSink> receiverLocator;

    private StationModel _station;
    private IAudioEffect _voicePreMic;

    private bool ambientCockpitEffectEnabled = true;

    private bool ambientCockpitIntercomEffectEnabled = true;
    private float radioEffectsRatio = 1.0f;
    private bool disposedValue;

    //   private readonly WaveFileWriter waveWriter;
    public ClientAudioProvider(double ambientOffset, Func<int, ITransmissionFrameSink> receiverLocator)
    {
        var waveFormat = Constants.OutputWaveFormat;
        jitter = new(waveFormat);
        ambientProvider = new AmbientProvider(waveFormat, ambientOffset);
        voiceLevelTracker = new AudioLevelTracker(waveFormat.SampleRate, useVoiceActivity: true, minLevelDb: -90f);
        this.receiverLocator = receiverLocator;

        var profileStore = GlobalSettingsStore.Instance.ProfileSettingsStore;
        profileStore.OnSettingChanged += OnProfileSettingChanged;

        // Initial settings.
        OnProfileSettingChanged(profileStore, new(ProfileSettingsKeys.AmbientCockpitNoiseEffect, profileStore.GetClientSettingBool(ProfileSettingsKeys.AmbientCockpitNoiseEffect)));
        OnProfileSettingChanged(profileStore, new(ProfileSettingsKeys.AmbientCockpitIntercomNoiseEffect, profileStore.GetClientSettingBool(ProfileSettingsKeys.AmbientCockpitIntercomNoiseEffect)));
        OnProfileSettingChanged(profileStore, new(ProfileSettingsKeys.RadioEffectsRatio, profileStore.GetClientSettingFloat(ProfileSettingsKeys.RadioEffectsRatio)));
    }

    private void OnProfileSettingChanged(object store, ProfileSettingsStore.SettingChangedEventArgs e)
    {
        switch (e.Key)
        {
            case ProfileSettingsKeys.AmbientCockpitNoiseEffect:
                ambientCockpitEffectEnabled = (bool)e.Value;
                break;
            case ProfileSettingsKeys.AmbientCockpitIntercomNoiseEffect:
                ambientCockpitIntercomEffectEnabled = (bool)e.Value;
                break;
            case ProfileSettingsKeys.RadioEffectsRatio:
                radioEffectsRatio = Math.Clamp((float)e.Value, 0f, 1f);
                break;
        }
    }

    public override void AddClientAudioSamples(ClientAudio audio)
    {
        var station = ResolveStation(audio.ClientGuid, audio.OriginalClientGuid, audio.Ambient);
        _ = ambientProvider.PrepareAsync(station);

        jitter.AddSamples(audio);

        LastUpdate = DateTime.Now.Ticks;
    }

    private static StationModel ResolveStation(Guid guid, Guid originalClientGuid, Ambient ambient)
    {
        var seat = 0;
        var resolvedGuid = guid != Guid.Empty ? guid : originalClientGuid;
        if (resolvedGuid != Guid.Empty &&
            ConnectedClientsSingleton.Instance.Clients.TryGetValue(resolvedGuid, out var client))
        {
            seat = client.Seat;
        }

        return StationModelFactory.Instance.Get(ambient?.abType ?? "", seat);
    }

    private void EnsureStation(StationModel station)
    {
        if (ReferenceEquals(_station, station))
            return;

        _station = station;
        _voicePreMic = station.CreateVoicePreMicEffect();
    }

    private void AddEncryptionFailureEffect(Span<float> pcmAudio)
    {
        for (var i = 0; i < pcmAudio.Length; i++) pcmAudio[i] = RandomFloat();
    }


    private float RandomFloat()
    {
        //random float at max volume at eights
        var f = _random.Next(-32768 / 8, 32768 / 8) / (float)32768;
        f = Math.Clamp(f, -1f, 1f);

        return f;
    }

    public void Tick(TimeSpan duration)
    {
        using var frame = jitter.Read(duration);
        if (frame.Voice.Length == 0)
        {
            // Likely case is idle client (transmissions are overall 'rare').
            return;
        }
        
        // Preprocess phase - coherent across all receivers, this is what happened on the *sender* side
        // (ie what the mic picked up).
        var station = ResolveStation(frame.Descriptor.Guid, frame.Descriptor.OriginalClientGuid, frame.Descriptor.Ambient);
        EnsureStation(station);

        using var processedVoice = new PooledArray<float>(frame.Voice.Length);
        frame.Voice.Span.CopyTo(processedVoice.Span);
        if (radioEffectsRatio >= 1f)
        {
            _voicePreMic.Process(processedVoice.Span);
        }
        else if (radioEffectsRatio > 0f)
        {
            using var filteredVoice = new PooledArray<float>(frame.Voice.Length);
            frame.Voice.Span.CopyTo(filteredVoice.Span);
            _voicePreMic.Process(filteredVoice.Span);
            WetDryBlendHelper.Blend(frame.Voice.Span, filteredVoice.Span, radioEffectsRatio, processedVoice.Span);
        }

        voiceLevelTracker.Process(processedVoice.Span);

        // Always compute and advance ambient, so that it's coherent.
        using var ambientBuffer = new PooledArray<float>(frame.Voice.Length);
        ambientProvider.Render(station, frame.Descriptor.Ambient, voiceLevelTracker.RmsLinear, ambientBuffer.Span);

        // Now fan-out to the sinks.
        var resolver = this.receiverLocator;
        var ambientCockpit = ambientCockpitEffectEnabled;
        var ambientIntercom = ambientCockpitIntercomEffectEnabled;

        foreach (var receiver in frame.Descriptor.Receivers)
        {
            var radioId = receiver.ReceivedRadio;
            if (radioId < 0 || radioId >= RadioProcessors.Length)
                continue;

            var endpoint = resolver(radioId);
            if (endpoint != null)
            {
                var audio = new PooledArray<float>(frame.Voice.Length);
                if (receiver.Decryptable)
                {
                    if (receiver.NoAudioEffects)
                    {
                        frame.Voice.Span.CopyTo(audio.Span);
                    }
                    else
                    {
                        var wantsAmbient = ambientCockpit && receiver.Modulation != Modulation.MIDS && (receiver.Modulation != Modulation.INTERCOM || ambientIntercom);
                        if (wantsAmbient)
                        {
                            TensorPrimitives.Add(processedVoice.Span, ambientBuffer.Span, audio.Span);
                        }
                        else
                        {
                            processedVoice.Span.CopyTo(audio.Span);
                        }
                    }
                }
                else
                {
                    AddEncryptionFailureEffect(audio.Span);
                }
                
                var transmissionFrame = new TransmissionFrame()
                {
                    Guid = frame.Descriptor.Guid,
                    OriginalClientGuid = frame.Descriptor.OriginalClientGuid,
                    Receiver = receiver,
                    Audio = audio, // frame owns audio.
                };

                RadioProcessors[radioId] ??= new();
                try
                {
                    // #FIXME: This should be one per emitter radio, not one per receiving radios.
                    RadioProcessors[radioId].Process(transmissionFrame);

                    endpoint.AddTransmissionFrame(transmissionFrame);
                }
                catch (Exception e)
                {
                    Logger.Warn(e, $"Processing failure on {radioId}");
                    transmissionFrame.Dispose();
                }
            }
        }
    }

    private void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
                GlobalSettingsStore.Instance.ProfileSettingsStore.OnSettingChanged -= OnProfileSettingChanged;

                foreach (var radioDsp in RadioProcessors)
                {
                    radioDsp?.Dispose();
                }

                ambientProvider.Dispose();
                jitter.Dispose();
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