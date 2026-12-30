using System;
using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Dsp;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using System.Numerics.Tensors;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Providers;

public sealed class ClientAudioProvider : AudioProvider, IDisposable
{
    private readonly Random _random = new();

    //progress per radio
    private readonly ClientTransmissionPipelineProvider[] RadioProcessors = new ClientTransmissionPipelineProvider[Constants.MAX_RADIOS];

    private readonly JitterBufferProviderInterface jitter;
    private readonly AmbientProvider ambientProvider;
    private readonly SpeechRmsTracker speechRmsTracker;

    private readonly Func<int, ITransmissionFrameSink> receiverLocator;

    private bool ambientCockpitEffectEnabled = true;

    private bool ambientCockpitIntercomEffectEnabled = true;
    private bool microphoneEffectsEnabled = true;

    // Of the last transmission
    private Station station;
    private Microphone microphone;
    private bool disposedValue;

    //   private readonly WaveFileWriter waveWriter;
    public ClientAudioProvider(Func<int, ITransmissionFrameSink> receiverLocator)
    {
        var waveFormat = Constants.OutputWaveFormat;
        jitter = new(waveFormat);
        ambientProvider = new AmbientProvider(waveFormat);
        speechRmsTracker = new SpeechRmsTracker(waveFormat.SampleRate);
        this.receiverLocator = receiverLocator;

        var profileStore = GlobalSettingsStore.Instance.ProfileSettingsStore;
        profileStore.OnSettingChanged += OnProfileSettingChanged;

        // Initial settings.
        OnProfileSettingChanged(profileStore, new(ProfileSettingsKeys.AmbientCockpitNoiseEffect, profileStore.GetClientSettingBool(ProfileSettingsKeys.AmbientCockpitNoiseEffect)));
        OnProfileSettingChanged(profileStore, new(ProfileSettingsKeys.AmbientCockpitIntercomNoiseEffect, profileStore.GetClientSettingBool(ProfileSettingsKeys.AmbientCockpitIntercomNoiseEffect)));
        OnProfileSettingChanged(profileStore, new(ProfileSettingsKeys.MicrophoneEffects, profileStore.GetClientSettingBool(ProfileSettingsKeys.MicrophoneEffects)));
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
            case ProfileSettingsKeys.MicrophoneEffects:
                microphoneEffectsEnabled = (bool)e.Value;
                break;
        }
    }

    public override void AddClientAudioSamples(ClientAudio audio)
    {
        jitter.AddSamples(audio);

        LastUpdate = DateTime.Now.Ticks;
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

        UpdateStation(frame.Descriptor);
        var usedMicrophone = microphoneEffectsEnabled ? microphone : null;
        using var voice = new PooledArray<float>(frame.Voice.Length);
        frame.Voice.Span.CopyTo(voice.Span);
        usedMicrophone?.Voice.Process(voice.Span);

        speechRmsTracker.Process(voice.Span);

        // The same for all receivers, so that it's coherent.
        var ambientCockpit = ambientCockpitEffectEnabled;
        using var ambientBuffer = new PooledArray<float>(frame.Voice.Length);
        if (ambientCockpit)
        {
            var ambient = station?.Background ?? frame.Descriptor.Ambient;
            ambientProvider.Render(ambient, speechRmsTracker.RmsLinear, ambientBuffer.Span);
            usedMicrophone?.Background.Process(ambientBuffer.Span);
        }

        // Now fan-out to the sinks.
        var resolver = this.receiverLocator;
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
                var receivedVoice = receiver.NoAudioEffects ? frame.Voice.Span : voice.Span;
                if (receiver.Decryptable)
                {
                    var wantsAmbient = ambientCockpit && receiver.Modulation != Modulation.MIDS && (receiver.Modulation != Modulation.INTERCOM || ambientIntercom);
                    if (wantsAmbient)
                    {
                        TensorPrimitives.Add(receivedVoice, ambientBuffer.Span, audio.Span);
                    }
                    else
                    {
                        receivedVoice.CopyTo(audio.Span);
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

    private void UpdateStation(TransmissionDescriptor transmission)
    {
        var current = StationProvider.Instance.GetStation(transmission.Unit, transmission.Ambient?.abType);
        if (current == station)
            return;

        station = current;
        microphone = StationProvider.Instance.CreateMicrophone(station, Constants.OutputWaveFormat);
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