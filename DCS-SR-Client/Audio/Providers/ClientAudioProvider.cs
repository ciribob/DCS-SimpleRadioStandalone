using System;
using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Wave;
using System.Numerics;
using System.Runtime.InteropServices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using NAudio.Effects;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using System.Collections.Immutable;
using System.Numerics.Tensors;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Providers;

public sealed class ClientAudioProvider : AudioProvider, IDisposable
{
    private readonly Random _random = new();

    //progress per radio
    private readonly ClientTransmissionPipelineProvider[] RadioProcessors = new ClientTransmissionPipelineProvider[Constants.MAX_RADIOS];

    private readonly JitterBufferProviderInterface jitter;
    private readonly AutomaticGainControlEffect automaticGainControl;
    private readonly Dictionary<string, int> ambientEffectsProgress = new();

    private readonly Func<int, ITransmissionFrameSink> receiverLocator;

    private readonly CachedAudioEffectProvider audioEffectProvider = CachedAudioEffectProvider.Instance;
    private bool ambientCockpitEffectEnabled = true;

    private float ambientCockpitEffectVolume = 1.0f;
    private bool ambientCockpitIntercomEffectEnabled = true;
    private bool disposedValue;

    //   private readonly WaveFileWriter waveWriter;
    public ClientAudioProvider(Func<int, ITransmissionFrameSink> receiverLocator)
    {
        var waveFormat = Constants.OutputWaveFormat;
        jitter = new(waveFormat);
        automaticGainControl = new();
        automaticGainControl.Configure(waveFormat);
        this.receiverLocator = receiverLocator;

        var profileStore = GlobalSettingsStore.Instance.ProfileSettingsStore;
        profileStore.OnSettingChanged += OnProfileSettingChanged;
        GlobalSettingsStore.Instance.OnSettingChanged += OnGlobalSettingChanged;

        // Initial settings.
        OnProfileSettingChanged(profileStore, new(ProfileSettingsKeys.AmbientCockpitNoiseEffect, profileStore.GetClientSettingBool(ProfileSettingsKeys.AmbientCockpitNoiseEffect)));
        OnProfileSettingChanged(profileStore, new(ProfileSettingsKeys.AmbientCockpitNoiseEffectVolume, profileStore.GetClientSettingFloat(ProfileSettingsKeys.AmbientCockpitNoiseEffectVolume)));
        OnProfileSettingChanged(profileStore, new(ProfileSettingsKeys.AmbientCockpitIntercomNoiseEffect, profileStore.GetClientSettingBool(ProfileSettingsKeys.AmbientCockpitIntercomNoiseEffect)));

        OnGlobalSettingChanged(GlobalSettingsStore.Instance, new(GlobalSettingsKeys.IncomingAudioAGC, GlobalSettingsStore.Instance.GetClientSettingBool(GlobalSettingsKeys.IncomingAudioAGC)));
        OnGlobalSettingChanged(GlobalSettingsStore.Instance, new(GlobalSettingsKeys.IncomingAudioAGCTarget, GlobalSettingsStore.Instance.GetClientSettingInt(GlobalSettingsKeys.IncomingAudioAGCTarget)));
        OnGlobalSettingChanged(GlobalSettingsStore.Instance, new(GlobalSettingsKeys.IncomingAudioAGCLevelMax, GlobalSettingsStore.Instance.GetClientSettingInt(GlobalSettingsKeys.IncomingAudioAGCLevelMax)));
    }

    private void OnProfileSettingChanged(object store, ProfileSettingsStore.SettingChangedEventArgs e)
    {
        switch (e.Key)
        {
            case ProfileSettingsKeys.AmbientCockpitNoiseEffect:
                ambientCockpitEffectEnabled = (bool)e.Value;
                break;
            case ProfileSettingsKeys.AmbientCockpitNoiseEffectVolume:
                ambientCockpitEffectVolume = VolumeConversionHelper.ConvertRadioVolumeSlider((float)e.Value, true);
                break;
            case ProfileSettingsKeys.AmbientCockpitIntercomNoiseEffect:
                ambientCockpitIntercomEffectEnabled = (bool)e.Value;
                break;
        }
    }

    private void OnGlobalSettingChanged(object store, GlobalSettingsStore.SettingChangedEventArgs e)
    {
        switch (e.Key)
        {
            case GlobalSettingsKeys.IncomingAudioAGC:
                automaticGainControl.Bypass = !(bool)e.Value;
                break;
            case GlobalSettingsKeys.IncomingAudioAGCTarget:
                automaticGainControl.TargetDb = (int)e.Value;
                break;
            case GlobalSettingsKeys.IncomingAudioAGCLevelMax:
                automaticGainControl.MaxGainDb = (int)e.Value;
                break;
        }
    }

    public override void AddClientAudioSamples(ClientAudio audio)
    {
        jitter.AddSamples(audio);

        LastUpdate = DateTime.Now.Ticks;
    }

    // #TODO: Move to dedicated audio provider.
    private void GetAmbientAudio(Ambient ambient, Span<float> pcmAudio)
    {
        var abType = ambient?.abType;

        if (string.IsNullOrEmpty(abType)) return;

        var effect = audioEffectProvider.GetAmbientEffect(abType);

        var vol = (float)VolumeConversionHelper.DecibelsToLinear(VolumeConversionHelper.GetTargetdB(effect.RMS, ambient.vol));

        var ambientEffectProg = ambientEffectsProgress;

        if (effect.Loaded)
        {
            var effectLength = effect.AudioEffectFloat.Length;
            var progress = ambientEffectProg.GetValueOrDefault(abType, 0);

            var vectorSize = Vector<float>.Count;
            var remainder = pcmAudio.Length % vectorSize;
            var limit = pcmAudio.Length - remainder;

            var effectVolume = vol * ambientCockpitEffectVolume;
            var v_effectVolume = new Vector<float>(effectVolume);
            var v_min = new Vector<float>(-1.0f);
            var v_max = new Vector<float>(1.0f);

            ref float pcmAudioPtr = ref MemoryMarshal.GetReference(pcmAudio);
            ref float effectPtr = ref effect.AudioEffectFloat[0];

            if (progress + vectorSize >= effectLength)
                progress = 0;

            for (var i = 0; i < limit; i += vectorSize)
            {
                var v_samples = Vector.LoadUnsafe(ref pcmAudioPtr, (nuint)i);
                var v_effect = Vector.LoadUnsafe(ref effectPtr, (nuint)progress);

                var v_mixed = v_samples + v_effect * v_effectVolume;

                var v_tooLow = Vector.LessThan(v_mixed, v_min);
                var v_tooHigh = Vector.GreaterThan(v_mixed, v_max);
                var v_outOfAudioBounds = Vector.BitwiseOr(v_tooLow, v_tooHigh);

                // If out of bounds, pick original audio , else pick v_mixed (with effect)
                var v_final = Vector.ConditionalSelect(v_outOfAudioBounds, v_samples, v_mixed);

                v_final.StoreUnsafe(ref pcmAudioPtr, (nuint)i);

                progress += vectorSize;
                if (progress >= effectLength)
                    progress = 0;
            }

            //should be impossible
            if (limit != pcmAudio.Length && (pcmAudio.Length - limit) + progress >= effectLength)
                progress = 0;

            for (var i = limit; i < pcmAudio.Length; i++)
            {
                var mixed = pcmAudio[i] + effect.AudioEffectFloat[progress] * effectVolume;

                if (mixed is > -1f and < 1f)
                {
                    pcmAudio[i] = mixed;
                }

                progress++;

                if (progress >= effectLength) progress = 0;
            }

            ambientEffectProg[abType] = progress;
        }
    }

    // #TODO: Move to dedicated audio provider.
    private void AdjustVolumeForLoss(Modulation modulation, double receivingPower, float lineOfSightLoss, Span<float> pcmAudio)
    {
        if (modulation == Modulation.MIDS || modulation == Modulation.SATCOM || modulation == Modulation.INTERCOM)
            return;


        var vectorSize = Vector<float>.Count;
        var remainder = pcmAudio.Length % vectorSize;
        var limit = pcmAudio.Length - remainder;


        // https://btburnett.com/csharp/2024/12/09/using-vectorization-in-csharp-to-boost-performance#lets-do-this

        var v_powerLossFactor = Vector<float>.One; // No loss.

        //add in radio loss
        //if less than loss reduce volume
        var applyPowerLoss = receivingPower > 0.85;
        if (applyPowerLoss) // less than 20% or lower left
            v_powerLossFactor -= new Vector<float>((float)receivingPower); //gives linear signal loss from 15% down to 0%

        var v_lineOfSightLossFactor = Vector<float>.One; // No loss.

        //0 is no loss so if more than 0 reduce volume
        var applyLineOfSightLoss = lineOfSightLoss > 0;
        if (applyLineOfSightLoss)
            v_lineOfSightLossFactor -= new Vector<float>(lineOfSightLoss);

        ref float pcmAudioPtr = ref MemoryMarshal.GetReference(pcmAudio);
        
        
        for (var i = 0; i < limit; i += vectorSize)
        {
            var v_samples = Vector.LoadUnsafe(ref pcmAudioPtr, (nuint)i);
            v_samples *= v_powerLossFactor;
            v_samples *= v_lineOfSightLossFactor;

            v_samples.StoreUnsafe(ref pcmAudioPtr, (nuint)i);
        }

        for (var i = remainder; i < pcmAudio.Length; i++)
        {
            var audioFloat = pcmAudio[i];

            
            if (applyPowerLoss)
                
                audioFloat = (float)(audioFloat * (1.0f - receivingPower));

            if (applyLineOfSightLoss) audioFloat = audioFloat * (1.0f - lineOfSightLoss);

            pcmAudio[i] = audioFloat;
        }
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

    public void Tick(int sampleCount)
    {
        using var frame = jitter.Read(sampleCount);
        if (frame.Voice.Length == 0)
        {
            // Likely case is idle client (transmissions are overall 'rare').
            return;
        }
        
        // Preprocess phase - coherent across all receivers, this is what happened on the *sender* side
        // (ie what the mic picked up).
        automaticGainControl.Process(frame.Voice.Span);

        // Always compute and advance ambient, so that it's coherent.
        using var ambientBuffer = new PooledArray<float>(frame.Voice.Length);
        ambientBuffer.Span.Clear();
        GetAmbientAudio(frame.Descriptor.Ambient, ambientBuffer.Span);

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
                    var wantsAmbient = ambientCockpit && receiver.Modulation != Modulation.MIDS && (receiver.Modulation != Modulation.INTERCOM || ambientIntercom);
                    if (wantsAmbient)
                    {
                        TensorPrimitives.Add(frame.Voice.Span, ambientBuffer.Span, audio.Span);
                    }
                    else
                    {
                        frame.Voice.Span.CopyTo(audio.Span);
                    }

                    AdjustVolumeForLoss(receiver.Modulation, receiver.ReceivingPower, receiver.LineOfSightLoss, audio.Span);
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
                GlobalSettingsStore.Instance.OnSettingChanged -= OnGlobalSettingChanged;
                GlobalSettingsStore.Instance.ProfileSettingsStore.OnSettingChanged -= OnProfileSettingChanged;

                foreach (var radioDsp in RadioProcessors)
                {
                    radioDsp?.Dispose();
                }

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