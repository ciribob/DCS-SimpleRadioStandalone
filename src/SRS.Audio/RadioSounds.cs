using System;
using SRS.Audio.Effects;
using SRS.Audio.RadioModels;

namespace SRS.Audio;

/// <summary>
///     The sounds and radio models that make a voice sound as if it came from a radio. They take time and memory to load,
///     so a program makes one of these and shares it. They are loaded when they are first needed.
/// </summary>
public sealed class RadioSounds
{
    private readonly Lazy<AudioEffectLibrary> _effects;
    private readonly Lazy<RadioModelFactory> _models = new(() => new RadioModelFactory());
    private readonly Lazy<StationModelFactory> _stations = new(() => new StationModelFactory());

    /// <param name="loader">For platforms where the sounds aren't files.</param>
    public RadioSounds(AudioEffectLibrary.EffectLoader loader = null)
    {
        _effects = new Lazy<AudioEffectLibrary>(() => new AudioEffectLibrary(loader));
    }

    public AudioEffectLibrary Effects => _effects.Value;
    internal RadioModelFactory Models => _models.Value;
    internal StationModelFactory Stations => _stations.Value;
}
