using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using NAudio.Effects;
using NAudio.Utils;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;
using SRS.Audio.Effects;
using SRS.Audio.Receiving;
using SRS.Protocol;
using SRS.Protocol.Player;

using SRS.Audio.RadioModels;

namespace SRS.Audio.Mixing;

/// <summary>What the sender's radio does to a voice, and making every voice about as loud.</summary>
internal sealed class ClientTransmissionPipelineProvider
{
    private readonly IClientAudioContext _context;
    private readonly AutomaticGainControlEffect _radioChainAgc = new()
    {
        // for the noise and tones of a radio as well, not just for voices: with it, quiet parts come up late
        UseVoiceDetection = false,
        RmsWindowMs = Constants.OUTPUT_AUDIO_LENGTH_MS
    };

    private readonly LimiterEffect _outputLimiter = new();

    public ClientTransmissionPipelineProvider(IClientAudioContext context)
    {
        _context = context;
        LoadTones();

        _outputLimiter.CeilingDb = -0.5f;
        _outputLimiter.LookaheadMs = 1f;
        _outputLimiter.Configure(AudioTime.OutputFormat);
        ApplyVoiceSettings();
        _radioChainAgc.Configure(AudioTime.OutputFormat);
    }

    private void ApplyVoiceSettings()
    {
        var voices = _context.Voices;
        _radioChainAgc.Bypass = !voices.IncomingAudioAGC;
        _radioChainAgc.TargetDb = Math.Clamp(voices.IncomingAudioAGCTarget, -60, 0);
        _radioChainAgc.MaxGainDb = voices.IncomingAudioAGCLevelMax;
        _radioChainAgc.AttackMs = Math.Clamp(voices.IncomingAudioAGCAttack, 1, 200);
        _radioChainAgc.ReleaseMs = Math.Clamp(voices.IncomingAudioAGCRelease, 10, 500);
    }

    private void ApplyGainControl(Span<float> buffer)
    {
        _radioChainAgc.Process(buffer);
        _outputLimiter.Process(buffer);
    }

    public void Process(TransmissionFrame frame)
    {
        // one snapshot for the whole buffer
        Settings = _context.Effects;
        ApplyToneSettings();
        ApplyVoiceSettings();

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
                radioModel = _context.Sounds.Models.LoadTxOrDefaultIntercom("intercom");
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

        if (Settings.RadioBackgroundNoise)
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
        radioModel.Effect.Encryption = Settings.RadioEncryptionEffects && (details.Modulation == Modulation.MIDS || details.Encryption > 0);
        return radioModel.Effect;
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

        ClientData sender = null;
        var guid = frame.Guid;
        if (guid == Guid.Empty)
        {
            guid = frame.OriginalClientGuid;
        }

        var candidateModel = string.Empty;
        if (Settings.PerRadioModelEffects && guid != Guid.Empty && _context.TryGetClient(guid, out sender))
        {
            if (sender != null && sender.RadioInfo != null && sender.RadioInfo.radios != null)
            {
                // Try to find which radio the transmission is coming from.
                // "best match".
                // #FIXME this doesn't discriminate if multiple radios are set to the same frequency
                var candidate = Array.Find(sender.RadioInfo.radios, radio => radio.modulation == frame.Receiver.Modulation && RadioData.FreqCloseEnough(frame.Receiver.Frequency, radio.freq));

                if (candidate != null)
                {
                    candidateModel = candidate.Model;
                }
            }
        }

        if (!TxRadioModels.TryGetValue(candidateModel, out var radioModel))
        {
            radioModel = _context.Sounds.Models.LoadTxOrDefaultRadio(candidateModel);
            TxRadioModels.Add(candidateModel, radioModel);
        }

        return radioModel;
    }

    private RadioEffectOptions Settings { get; set; }
    private float RadioEffectsRatio => Math.Clamp(Settings.EffectsRatio, 0f, 1f);
    private bool ClippingEnabled => RadioEffectsRatio > 0f && Settings.RadioEffectsClipping;

    private void ApplyToneSettings()
    {
        var nato = ToneProviders[CachedAudioEffect.AudioEffectTypes.NATO_TONE];
        nato.Enabled = Settings.NatoTone;
        nato.Volume = Settings.NatoToneVolume;

        var haveQuick = ToneProviders[CachedAudioEffect.AudioEffectTypes.HAVEQUICK_TONE];
        haveQuick.Enabled = Settings.HaveQuickTone;
        haveQuick.Volume = Settings.HaveQuickToneVolume;
    }

    private IDictionary<string, TxRadioModel> TxRadioModels { get; } = new Dictionary<string, TxRadioModel>();
    private IReadOnlyDictionary<CachedAudioEffect.AudioEffectTypes, VolumeCachedEffectProvider> ToneProviders { get; set; }

    private void LoadTones()
    {
        var loadedTones = new Dictionary<CachedAudioEffect.AudioEffectTypes, VolumeCachedEffectProvider>();

        var effectProvider = _context.Sounds.Effects;
        loadedTones.Add(CachedAudioEffect.AudioEffectTypes.NATO_TONE, new VolumeCachedEffectProvider(new CachedEffectProvider(effectProvider.NATOTone)));
        loadedTones.Add(CachedAudioEffect.AudioEffectTypes.HAVEQUICK_TONE, new VolumeCachedEffectProvider(new CachedEffectProvider(effectProvider.HAVEQUICKTone)));

        ToneProviders = loadedTones.ToFrozenDictionary();
    }

}
