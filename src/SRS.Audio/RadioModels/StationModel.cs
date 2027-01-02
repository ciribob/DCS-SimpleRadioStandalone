using System;
using System.Threading.Tasks;
using NAudio.Effects;
using NLog;
using SRS.Audio.Effects;
using SRS.Audio.RadioModels.Dto;

namespace SRS.Audio.RadioModels;

/// <summary>Where somebody sits: the background there, and what their microphone does to it and to their voice.</summary>
internal sealed class StationModel
{
    public const float DefaultAmbientReferenceDb = -16.5f;

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IEffect _ambientPreMic;
    private readonly object _lock = new();
    private readonly IEffect _voicePreMic;
    private Task<float> _ambientRms;

    public StationModel(string ambientTrack, IEffect voicePreMic, IEffect ambientPreMic, float ambientReferenceDb)
    {
        AmbientTrack = ambientTrack;
        _voicePreMic = voicePreMic;
        _ambientPreMic = ambientPreMic;
        AmbientReferenceDb = float.IsFinite(ambientReferenceDb) ? ambientReferenceDb : DefaultAmbientReferenceDb;
    }

    /// <summary>The name of the sound of this cockpit. Empty if it has none.</summary>
    public string AmbientTrack { get; }

    /// <summary>How loud it is compared with a voice, in dB, before what the sender and the player add.</summary>
    public float AmbientReferenceDb { get; }

    public IAudioEffect CreateVoicePreMicEffect()
    {
        return CreateEffect(_voicePreMic);
    }

    public IAudioEffect CreateAmbientPreMicEffect()
    {
        return CreateEffect(_ambientPreMic);
    }

    /// <summary>
    ///     How loud the background is once it has gone through the microphone, as RMS. 0 without one. Worked out once, in the
    ///     background: that takes too long for the thread that plays.
    /// </summary>
    public Task<float> MeasureAmbientAsync(AudioEffectLibrary effects)
    {
        if (string.IsNullOrEmpty(AmbientTrack)) return Task.FromResult(0f);

        lock (_lock)
        {
            return _ambientRms ??= Task.Run(() => MeasureAmbient(effects));
        }
    }

    internal static IAudioEffect CreateEffect(IEffect effect)
    {
        var audioEffect = effect?.ToAudioEffect() ?? new Effects.EffectChain { Effects = [] };
        audioEffect.Configure(AudioTime.OutputFormat);
        return audioEffect;
    }

    private float MeasureAmbient(AudioEffectLibrary effects)
    {
        try
        {
            var source = effects.GetAmbientEffect(AmbientTrack).AudioEffectFloat;
            if (source == null || source.Length == 0) return 0f;

            // the second time round, as it goes on from there
            using var scratch = new PooledArray<float>(source.Length);
            var effect = CreateAmbientPreMicEffect();
            source.AsSpan().CopyTo(scratch.Span);
            effect.Process(scratch.Span);
            source.AsSpan().CopyTo(scratch.Span);
            effect.Process(scratch.Span);

            var rmsDb = Decibels.CalculateRMS(scratch.Span);
            return rmsDb <= -96.5 ? 0f : (float)Decibels.DecibelsToLinear(rmsDb);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Unable to measure ambient \"{AmbientTrack}\"");
            return 0f;
        }
    }
}
