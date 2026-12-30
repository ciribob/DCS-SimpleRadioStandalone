using System;
using NAudio.Effects;
using SRS.Audio.Effects;
using SRS.Protocol.Player;

namespace SRS.Audio.Receiving;

/// <summary>The cockpit of one sender, which repeats, as loud as it is there compared with their voice.</summary>
internal sealed class AmbientProvider
{
    // the usual level of a voice, until enough of this one was heard
    private static readonly float UsualVoice = (float)Decibels.DecibelsToLinear(-22);
    private static readonly TimeSpan Attack = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan Release = TimeSpan.FromSeconds(1);

    // the volume comes from other programs. Beyond this there is only cockpit, and far beyond it no number any more
    private const float LoudestVolume = 10;

    private readonly IClientAudioContext _context;
    private readonly GainEffect _gain = new();
    private CachedAudioEffect _cockpit;
    private bool _hasGain;
    private CachedEffectProvider _sound;
    private string _type;
    private float _voice = UsualVoice;

    public AmbientProvider(IClientAudioContext context)
    {
        _context = context;
        _gain.Configure(AudioTime.OutputFormat);
    }

    /// <summary>The next stretch of it, or silence.</summary>
    /// <param name="voice">How loud the voice is now, as RMS. 0 if that isn't known.</param>
    public void Render(Ambient ambient, float voice, Span<float> audio)
    {
        audio.Clear();
        if (audio.IsEmpty) return;

        if (ambient?.abType != _type) Load(ambient?.abType);
        if (_sound is not { Active: true }) return;

        if (voice > 0 && float.IsFinite(voice))
        {
            var constant = voice > _voice ? Attack : Release;
            var time = AudioTime.OfSamples(audio.Length, AudioTime.OutputFormat.SampleRate);
            _voice += (float)((voice - _voice) * (1 - Math.Exp(-time / constant)));
        }

        _gain.LinearGain = Gain(ambient?.vol ?? 0);
        if (!_hasGain)
        {
            // it starts at 1 and changes slowly: let it settle on silence, or the first moment is too loud
            for (var samples = AudioTime.OutputFormat.SampleRate / 10; samples > 0; samples -= audio.Length)
                _gain.Process(audio[..Math.Min(samples, audio.Length)]);
            _hasGain = true;
        }

        _sound.Read(audio);
        _gain.Process(audio);
    }

    /// <param name="volume">Of the cockpit, as a fraction of the voice.</param>
    private float Gain(float volume)
    {
        var setting = Decibels.ConvertRadioVolumeSlider(_context.Effects.AmbientCockpitNoiseVolume, true);
        var recorded = Decibels.DecibelsToLinear(_cockpit.RMS);
        if (!(volume > 0) || recorded <= 1e-9) return 0;

        return (float)((double)_voice * Math.Min(volume, LoudestVolume) * setting / recorded);
    }

    private void Load(string type)
    {
        _type = type;
        _cockpit = string.IsNullOrEmpty(type) ? null : _context.Sounds.Effects.GetAmbientEffect(type);
        _sound = _cockpit == null ? null : new CachedEffectProvider(_cockpit);
    }
}
