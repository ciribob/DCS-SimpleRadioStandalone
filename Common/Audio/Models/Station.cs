using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using NAudio.Effects;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;

/// <summary>
/// Where somebody talks from: a cockpit, a vehicle or a control room. See Stations/HOWTO.md.
/// </summary>
/// <param name="Microphone">The name of a file in Stations/Microphones, or null to leave the voice as it is.</param>
/// <param name="Sound">Replaces the background sound that the sender names. Null to keep that one.</param>
/// <param name="Volume">The loudness of <paramref name="Sound"/> compared with the voice.</param>
public sealed record Station(string Microphone = null, string Sound = null, float Volume = 0.1f)
{
    /// <summary>What to play behind the voice, or null if the sender decides that.</summary>
    public Ambient Background { get; } = string.IsNullOrEmpty(Sound)
        ? null
        : new Ambient { abType = Sound, vol = Volume, engineOn = true, open = false };
}

/// <summary>What a microphone, and the mask around it if there is one, does to the sound. For one person talking.</summary>
public sealed class Microphone
{
    internal Microphone(Dto.Microphone settings, WaveFormat format)
    {
        Voice = settings.Voice.ToAudioEffect();
        Background = settings.Background.ToAudioEffect();
        Voice.Configure(format);
        Background.Configure(format);
    }

    public IAudioEffect Voice { get; }

    /// <summary>For the noise around the person: how much of it gets in, and which part.</summary>
    public IAudioEffect Background { get; }
}
