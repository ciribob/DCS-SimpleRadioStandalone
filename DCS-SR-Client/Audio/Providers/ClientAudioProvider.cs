using System;
using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Wave;
using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using NAudio.Effects;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Providers;

public class ClientAudioProvider : AudioProvider
{
    private readonly Random _random = new();
    public static readonly int MaxSamples = Constants.OUTPUT_SAMPLE_RATE * 120 / 1000; // 120ms is the max opus frame size.

    //progress per radio
    private JitterBufferProviderInterface[] JitterBufferProviderInterface { get; } = new JitterBufferProviderInterface[Constants.MAX_RADIOS];
    private Dictionary<string, int>[] AmbientEffectsProgress { get; } = new Dictionary<string, int>[Constants.MAX_RADIOS];
    private AutomaticGainControlEffect[] AutomaticGainControls { get; } = new AutomaticGainControlEffect[Constants.MAX_RADIOS];
    private ClientTransmissionPipelineProvider[] Pipelines { get; } = new ClientTransmissionPipelineProvider[Constants.MAX_RADIOS];

    private readonly CachedAudioEffectProvider audioEffectProvider = CachedAudioEffectProvider.Instance;
    private bool ambientCockpitEffectEnabled = true;

    private float ambientCockpitEffectVolume = 1.0f;
    private bool ambientCockpitIntercomEffectEnabled = true;

    //   private readonly WaveFileWriter waveWriter;
    public ClientAudioProvider()
    {
        var waveFormat = Constants.OutputWaveFormat;
        for (var i = 0; i < JitterBufferProviderInterface.Length; ++i)
        {
            JitterBufferProviderInterface[i] = new(waveFormat);
            AmbientEffectsProgress[i] = new();
            AutomaticGainControls[i] = new();
            AutomaticGainControls[i].Configure(waveFormat);
            Pipelines[i] = new();
        }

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
                foreach (var agcEffect in AutomaticGainControls)
                {
                    agcEffect.Bypass = !(bool)e.Value;
                }
                break;
            case GlobalSettingsKeys.IncomingAudioAGCTarget:
                foreach (var agcEffect in AutomaticGainControls)
                {
                    agcEffect.TargetDb = (int)e.Value;
                }
                break;
            case GlobalSettingsKeys.IncomingAudioAGCLevelMax:
                foreach (var agcEffect in AutomaticGainControls)
                {
                    agcEffect.MaxGainDb = (int)e.Value;
                }
                break;
        }
    }

    public override int AddClientAudioSamples(ClientAudio audio)
    {
        //sort out volume
        //            var timer = new Stopwatch();
        //            timer.Start();

        var newTransmission = LikelyNewTransmission();

        using var pcmFloats = new PooledArray<float>(MaxSamples);
        var decodedLength = 0;
        // Target buffer contains at least one frame.
        try
        {
            decodedLength = _decoder.DecodeFloat(audio.EncodedAudio, pcmFloats.Span, newTransmission);
            if (decodedLength <= 0)
            {
                Logger.Info("Failed to decode audio from Packet for client");
                return 0;
            }
        }
        catch (Exception e)
        {
            Logger.Warn(e, "Error decoding audio packet.");
            return 0;
        }

        //convert the byte buffer to a wave buffer
        //   var waveBuffer = new WaveBuffer(tmp);

        // waveWriter.WriteSamples(tmp,0,tmp.Length);
        var
            decrytable =
                audio.Decryptable /* || (audio.Encryption == 0) <--- this test has already been performed by all callers and would require another call to check for STRICT_AUDIO_ENCRYPTION */;

        LastUpdate = DateTime.Now.Ticks;

        // Give it a 'real' array for returning.
        // Most of the time, we shouldn't need 120ms of audio, typically more 20-40ms.
        var decodedAudio = new float[decodedLength];
        pcmFloats.Span.Slice(0, decodedLength).CopyTo(decodedAudio.AsSpan(0, decodedLength));

        //return and skip jitter buffer if its passthrough as its local mic
        var jitter = new JitterBufferAudio
        {
            Audio = decodedAudio,
            PacketNumber = audio.PacketNumber,
            Decryptable = decrytable,
            Modulation = (Modulation)audio.Modulation,
            ReceivedRadio = audio.ReceivedRadio,
            Volume = audio.Volume,
            IsSecondary = audio.IsSecondary,
            Frequency = audio.Frequency,
            NoAudioEffects = audio.NoAudioEffects,
            Guid = audio.ClientGuid,
            OriginalClientGuid = audio.OriginalClientGuid,
            Encryption = audio.Encryption,
            ReceivingPower = audio.RecevingPower,
            LineOfSightLoss = audio.LineOfSightLoss,
            Ambient = audio.Ambient.Copy(),
        };

        JitterBufferProviderInterface[audio.ReceivedRadio].AddSamples(jitter);
        return decodedLength;
    }

    // #TODO: Move to dedicated audio provider.
    private void AddCockpitAmbientAudio(int receiveRadio, Modulation modulation, Ambient ambient, Span<float> pcmAudio)
    {
        //Add cockpit effect - but not for Intercom unless you specifically opt in
        //for MIDS - disable ambient volume for now
        if (!ambientCockpitEffectEnabled || (modulation == Modulation.INTERCOM && !ambientCockpitIntercomEffectEnabled) 
                                         || modulation == Modulation.MIDS)
            return;

        // ambient = new Ambient()
        // {
        //     abType = "uh1",
        //     vol = 100f
        // };
        //
        var abType = ambient?.abType;

        if (string.IsNullOrEmpty(abType)) return;

        var effect = audioEffectProvider.GetAmbientEffect(abType);
        
        var vol = (float) VolumeConversionHelper.DecibelsToLinear(VolumeConversionHelper.GetTargetdB( effect.RMS,ambient.vol));
        
        var ambientEffectProg = AmbientEffectsProgress[receiveRadio];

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

    public TransmissionSegment Read(int radioId, int desired)
    {
        if (desired == 0)
            return null;

        var transmission = JitterBufferProviderInterface[radioId].Read(desired);
        if (transmission.PCMAudioLength == 0)
        {
            ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].ReceivedFrom = Guid.Empty;
            ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].IsReceiving = false;
            return null;
        }

        ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].ReceivedFrom = transmission.Guid;
        ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].IsReceiving = true;

        var pcmSpan = transmission.PCMMonoAudio.AsSpan(0, transmission.PCMAudioLength);
        AutomaticGainControls[radioId].Process(pcmSpan);
        

        var segment = new TransmissionSegment(transmission);
        var segmentAudio = segment.Audio.AsSpan();
        if (transmission.Decryptable)
        {
            
            //adjust for LOS + Distance + Volume
            AdjustVolumeForLoss(transmission.Modulation, transmission.ReceivingPower, transmission.LineOfSightLoss, segmentAudio);
            AddCockpitAmbientAudio(transmission.ReceivedRadio, transmission.Modulation, transmission.Ambient, segmentAudio);
        }
        else
        {
            AddEncryptionFailureEffect(segmentAudio);
        }

        Pipelines[radioId].Process(transmission, segmentAudio);

        JitterBufferProviderInterface[radioId].Dispose(ref transmission);
        return segment;
    }
}