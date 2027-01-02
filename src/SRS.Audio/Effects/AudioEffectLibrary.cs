using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SRS.Audio.Effects;

/// <summary>The sounds in the folder AudioEffects: the starts and ends of transmissions, tones, and cockpits.</summary>
public sealed class AudioEffectLibrary
{
    public delegate Stream EffectLoader(string fileName);

    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "AudioEffects");

    private const int MaxAmbient = 1000; // SRS has about 50

    private readonly ConcurrentDictionary<string, CachedAudioEffect> _ambient = new();
    private readonly EffectLoader _loader;

    /// <param name="loader">For platforms where the sounds aren't files.</param>
    public AudioEffectLibrary(EffectLoader loader = null)
    {
        _loader = loader;

        RadioTransmissionStart = LoadAll(CachedAudioEffect.AudioEffectTypes.RADIO_TRANS_START);
        RadioTransmissionEnd = LoadAll(CachedAudioEffect.AudioEffectTypes.RADIO_TRANS_END);
        IntercomTransmissionStart = LoadAll(CachedAudioEffect.AudioEffectTypes.INTERCOM_TRANS_START);
        IntercomTransmissionEnd = LoadAll(CachedAudioEffect.AudioEffectTypes.INTERCOM_TRANS_END);

        KY58EncryptionTransmitTone = Load(CachedAudioEffect.AudioEffectTypes.KY_58_TX);
        KY58EncryptionEndTone = Load(CachedAudioEffect.AudioEffectTypes.KY_58_RX);
        NATOTone = Load(CachedAudioEffect.AudioEffectTypes.NATO_TONE);
        MIDSTransmitTone = Load(CachedAudioEffect.AudioEffectTypes.MIDS_TX);
        MIDSEndTone = Load(CachedAudioEffect.AudioEffectTypes.MIDS_TX_END);
        HAVEQUICKTone = Load(CachedAudioEffect.AudioEffectTypes.HAVEQUICK_TONE);
    }

    // what the player can choose from. Never empty
    public IReadOnlyList<CachedAudioEffect> RadioTransmissionStart { get; }
    public IReadOnlyList<CachedAudioEffect> RadioTransmissionEnd { get; }
    public IReadOnlyList<CachedAudioEffect> IntercomTransmissionStart { get; }
    public IReadOnlyList<CachedAudioEffect> IntercomTransmissionEnd { get; }

    public CachedAudioEffect KY58EncryptionTransmitTone { get; }
    public CachedAudioEffect KY58EncryptionEndTone { get; }
    public CachedAudioEffect NATOTone { get; }
    public CachedAudioEffect MIDSTransmitTone { get; }
    public CachedAudioEffect MIDSEndTone { get; }
    public CachedAudioEffect HAVEQUICKTone { get; }

    /// <summary>The sound with this name, or the first one if it isn't there any more.</summary>
    public CachedAudioEffect RadioStart(string fileName)
    {
        return Find(RadioTransmissionStart, fileName);
    }

    /// <summary>The sound with this name, or the first one if it isn't there any more.</summary>
    public CachedAudioEffect RadioEnd(string fileName)
    {
        return Find(RadioTransmissionEnd, fileName);
    }

    /// <summary>The sound with this name, or the first one if it isn't there any more.</summary>
    public CachedAudioEffect IntercomStart(string fileName)
    {
        return Find(IntercomTransmissionStart, fileName);
    }

    /// <summary>The sound with this name, or the first one if it isn't there any more.</summary>
    public CachedAudioEffect IntercomEnd(string fileName)
    {
        return Find(IntercomTransmissionEnd, fileName);
    }

    /// <summary>The background of a cockpit. Loaded when it is first heard, and kept.</summary>
    /// <param name="name">Another player says it, so it can be anything. Only its letters, digits, - and _ count.</param>
    public CachedAudioEffect GetAmbientEffect(string name)
    {
        // or it could be a whole path, even one on another computer: Path.Combine takes that as it is
        name = string.Concat(name.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')).ToLowerInvariant();
        if (_ambient.Count >= MaxAmbient && !_ambient.ContainsKey(name)) name = "";

        return _ambient.GetOrAdd(name, key => new CachedAudioEffect(
            CachedAudioEffect.AudioEffectTypes.AMBIENT_COCKPIT, key + ".wav", Path.Combine(Folder, "Ambient", key + ".wav"),
            _loader));
    }

    private static CachedAudioEffect Find(IReadOnlyList<CachedAudioEffect> effects, string fileName)
    {
        foreach (var effect in effects)
            if (effect.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase))
                return effect;
        return effects[0];
    }

    private CachedAudioEffect Load(CachedAudioEffect.AudioEffectTypes type)
    {
        return new CachedAudioEffect(type, _loader);
    }

    /// <summary>Every file whose name starts with the type. Without any, one that is silent.</summary>
    private List<CachedAudioEffect> LoadAll(CachedAudioEffect.AudioEffectTypes type)
    {
        var effects = new List<CachedAudioEffect>();
        if (Directory.Exists(Folder))
            foreach (var path in Directory.EnumerateFiles(Folder))
            {
                var name = Path.GetFileName(path);
                if (!name.StartsWith(type.ToString(), StringComparison.OrdinalIgnoreCase)) continue;

                var effect = new CachedAudioEffect(type, name, path, _loader);
                if (effect.AudioEffectFloat != null) effects.Add(effect);
            }

        if (effects.Count == 0) effects.Add(Load(type));
        return effects;
    }
}
