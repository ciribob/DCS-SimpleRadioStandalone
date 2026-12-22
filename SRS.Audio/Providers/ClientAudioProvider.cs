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

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

public class ClientAudioProvider : AudioProvider
{
    private readonly Random _random = new();
    public static readonly int MaxSamples = Constants.OUTPUT_SAMPLE_RATE * 120 / 1000; // 120ms is the max opus frame size.

    //progress per radio
    private readonly Dictionary<string, int>[] ambientEffectProgress;

    private readonly CachedAudioEffectProvider audioEffectProvider = CachedAudioEffectProvider.Instance;
    private readonly ClientTransmissionPipelineProvider pipeline;

    private readonly IClientAudioContext _context;
    private readonly SpeexPreprocessorProvider preprocessProvider = new SpeexPreprocessorProvider();
    private ClientSettings preprocessorSettings;

    //   private readonly WaveFileWriter waveWriter;
    public ClientAudioProvider(IClientAudioContext context)
    {
        _context = context;
        pipeline = new ClientTransmissionPipelineProvider(context);

        var radios = Constants.MAX_RADIOS;
        JitterBufferProviderInterface =
                new JitterBufferProviderInterface[radios];

        for (var i = 0; i < radios; i++)
            JitterBufferProviderInterface[i] =
                new JitterBufferProviderInterface(new WaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1));
        //    waveWriter = new NAudio.Wave.WaveFileWriter($@"C:\\temp\\output{RandomFloat()}.wav", new WaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1));


        ambientEffectProgress = new Dictionary<string, int>[radios];

        for (var i = 0; i < radios; i++) ambientEffectProgress[i] = new Dictionary<string, int>();
    }

    private JitterBufferProviderInterface[] JitterBufferProviderInterface { get; }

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

        //convert the byte buffer to a wave buffer
        //   var waveBuffer = new WaveBuffer(tmp);

        // waveWriter.WriteSamples(tmp,0,tmp.Length);
        var
            decrytable =
                audio.Decryptable /* || (audio.Encryption == 0) <--- this test has already been performed by all callers and would require another call to check for STRICT_AUDIO_ENCRYPTION */;

        LastUpdate = MonotonicClock.Ticks;

        // Give it a 'real' array for returning.
        // Most of the time, we shouldn't need 120ms of audio, typically more 20-40ms.
        var decodedAudio = new float[decodedLength];
        pcmFloats.Array.AsSpan(0, decodedLength).CopyTo(decodedAudio.AsSpan(0, decodedLength));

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

    // on the thread that uses the preprocessor
    private void ApplyPreprocessorSettings()
    {
        // settings never change in place, so the same object means there is nothing to do
        var settings = _context.Settings.Current;
        if (ReferenceEquals(settings, preprocessorSettings)) return;
        preprocessorSettings = settings;

        //From https://github.com/mumble-voip/mumble/blob/a189969521081565b8bda93d253670370778d471/src/mumble/Settings.cpp
        //and  https://github.com/mumble-voip/mumble/blob/3ffd9ad3ed18176774d8e1c64a96dffe0de69655/src/mumble/AudioInput.cpp#L605
        var speex = preprocessProvider.Preprocessor;
        if (settings.IncomingAudioAgc != speex.AutomaticGainControl) speex.AutomaticGainControl = settings.IncomingAudioAgc;
        if (settings.IncomingAudioAgcTarget != speex.AutomaticGainControlTarget) speex.AutomaticGainControlTarget = settings.IncomingAudioAgcTarget;
        if (settings.IncomingAudioAgcDecrement != speex.AutomaticGainControlDecrement) speex.AutomaticGainControlDecrement = settings.IncomingAudioAgcDecrement;
        if (settings.IncomingAudioAgcLevelMax != speex.AutomaticGainControlMaxGain) speex.AutomaticGainControlMaxGain = settings.IncomingAudioAgcLevelMax;

        if (settings.IncomingAudioDenoise != speex.Denoise) speex.Denoise = settings.IncomingAudioDenoise;
        if (settings.IncomingAudioDenoiseAttenuation != speex.DenoiseAttenuation) speex.DenoiseAttenuation = settings.IncomingAudioDenoiseAttenuation;
    }

    // #TODO: Move to dedicated audio provider.
    private void AddCockpitAmbientAudio(int receiveRadio, Modulation modulation, Ambient ambient, Span<float> pcmAudio)
    {
        //Add cockpit effect - but not for Intercom unless you specifically opt in
        //for MIDS - disable ambient volume for now
        var settings = _context.Profile.Current;
        if (!settings.AmbientCockpitNoise || (modulation == Modulation.INTERCOM && !settings.AmbientCockpitIntercomNoise) 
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
        
        var ambientEffectProg = ambientEffectProgress[receiveRadio];

        if (effect.Loaded)
        {
            var cockpitVolume = VolumeConversionHelper.ConvertRadioVolumeSlider(settings.AmbientCockpitNoiseVolume, true);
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

    public TransmissionSegment Read(int radioId, int desired)
    {
        if (desired == 0)
            return null;

        var transmission = JitterBufferProviderInterface[radioId].Read(desired);
        if (transmission.PCMAudioLength == 0)
            return null;

        ApplyPreprocessorSettings();
        preprocessProvider.Read(transmission.PCMMonoAudio, 0, transmission.PCMAudioLength);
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

        pipeline.Process(transmission, segmentAudio);

        JitterBufferProviderInterface[radioId].Dispose(ref transmission);
        return segment;
    }
}