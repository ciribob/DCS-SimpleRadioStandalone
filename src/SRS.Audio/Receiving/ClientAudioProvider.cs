using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using NAudio.Wave;
using SRS.Audio.Dsp;
using SRS.Audio.Effects;
using SRS.Audio.Mixing;
using SRS.Audio.ThirdParty.Speex;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Audio.Receiving;

internal class ClientAudioProvider : AudioProvider
{
    private readonly Random _random = new();
    public static readonly int MaxSamples = Constants.OUTPUT_SAMPLE_RATE * 120 / 1000; // 120ms is the max opus frame size.

    //progress per radio
    private readonly Dictionary<string, int>[] _ambientEffectProgress;

    private readonly AudioEffectLibrary _audioEffectProvider;
    private readonly ClientTransmissionPipelineProvider _pipeline;

    private readonly IClientAudioContext _context;
    private readonly SpeexPreprocessorProvider _preprocessProvider = new SpeexPreprocessorProvider();

    public ClientAudioProvider(IClientAudioContext context)
    {
        _context = context;
        _audioEffectProvider = context.Sounds.Effects;
        _pipeline = new ClientTransmissionPipelineProvider(context);

        var radios = Constants.MAX_RADIOS;
        VoiceJitterBuffer =
                new VoiceJitterBuffer[radios];

        for (var i = 0; i < radios; i++)
            VoiceJitterBuffer[i] =
                new VoiceJitterBuffer(new WaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1));


        _ambientEffectProgress = new Dictionary<string, int>[radios];

        for (var i = 0; i < radios; i++) _ambientEffectProgress[i] = new Dictionary<string, int>();
    }

    private VoiceJitterBuffer[] VoiceJitterBuffer { get; }

    /// <summary>When its last packet came, as <see cref="MonotonicClock" /> ticks.</summary>
    internal long LastHeard { get; set; }

    public override int AddClientAudioSamples(ClientAudio audio)
    {
        //sort out volume

        var newTransmission = LikelyNewTransmission();

        using var pcmFloats = new PooledArray<float>(MaxSamples);
        var decodedLength = 0;
        // Target buffer contains at least one frame.
        try
        {
            decodedLength = _decoder.DecodeFloat(audio.EncodedAudio, new Memory<float>(pcmFloats.Array, 0, pcmFloats.Length), newTransmission);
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

        var
            decrytable =
                audio.Decryptable /* || (audio.Encryption == 0) <--- this test has already been performed by all callers and would require another call to check for STRICT_AUDIO_ENCRYPTION */;

        LastUpdate = MonotonicClock.Ticks;

        // Give it a 'real' array for returning.
        // Most of the time, we shouldn't need 120ms of audio, typically more 20-40ms.
        var decodedAudio = new float[decodedLength];
        pcmFloats.Array.AsSpan(0, decodedLength).CopyTo(decodedAudio.AsSpan(0, decodedLength));
        // here the sound comes in whole frames. Devices can read any amount
        _preprocessProvider.Process(decodedAudio, _context.Voices);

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

        VoiceJitterBuffer[audio.ReceivedRadio].AddSamples(jitter);
        return decodedLength;
    }

    // #TODO: Move to dedicated audio provider.
    private void AddCockpitAmbientAudio(int receiveRadio, Modulation modulation, Ambient ambient, Span<float> pcmAudio)
    {
        //Add cockpit effect - but not for Intercom unless you specifically opt in
        //for MIDS - disable ambient volume for now
        var settings = _context.Effects;
        if (!settings.AmbientCockpitNoise || (modulation == Modulation.INTERCOM && !settings.AmbientCockpitIntercomNoise) 
                                         || modulation == Modulation.MIDS)
            return;

        var abType = ambient?.abType;

        if (string.IsNullOrEmpty(abType)) return;

        var effect = _audioEffectProvider.GetAmbientEffect(abType);
        
        var vol = (float) Decibels.DecibelsToLinear(Decibels.GetTargetdB( effect.RMS,ambient.vol));
        
        var ambientEffectProg = _ambientEffectProgress[receiveRadio];

        if (effect is { Loaded: true, AudioEffectFloat.Length: > 0 })
        {
            var cockpitVolume = Decibels.ConvertRadioVolumeSlider(settings.AmbientCockpitNoiseVolume, true);
            ambientEffectProg[abType] = VoiceMath.MixLoop(pcmAudio, effect.AudioEffectFloat, vol * cockpitVolume,
                ambientEffectProg.GetValueOrDefault(abType, 0));
        }
    }

    // #TODO: Move to dedicated audio provider.
    private void AdjustVolumeForLoss(Modulation modulation, double receivingPower, float lineOfSightLoss, Span<float> pcmAudio)
    {
        if (modulation == Modulation.MIDS || modulation == Modulation.SATCOM || modulation == Modulation.INTERCOM)
            return;

        VoiceMath.Multiply(pcmAudio, VoiceMath.VolumeAfterLoss(receivingPower, lineOfSightLoss));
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

    public void Clear()
    {
        foreach (var buffer in VoiceJitterBuffer) buffer.Clear();
    }

    public TransmissionSegment Read(int radioId, int desired)
    {
        if (desired == 0)
            return null;

        var transmission = VoiceJitterBuffer[radioId].Read(desired);
        if (transmission.PCMAudioLength == 0)
            return null;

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

        _pipeline.Process(transmission, segmentAudio);

        VoiceJitterBuffer[radioId].Dispose(ref transmission);
        return segment;
    }
}