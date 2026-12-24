using System.Diagnostics.CodeAnalysis;
using System.Linq;
using SRS.Audio;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Client.Core;

/// <summary>What the audio code needs to know about a client.</summary>
/// <remarks>
///     Audio threads read this for every buffer. Settings never change in place, so as long as they are the same objects
///     the options made from them are used again. Two threads may make the same options at once, which does no harm.
/// </remarks>
internal sealed class SessionAudioContext(ClientSession session) : IClientAudioContext
{
    private volatile FromProfile? _effects;
    private volatile FromSettings? _fromSettings;

    public RadioSounds Sounds => session.Sounds;

    public RadioEffectOptions Effects
    {
        get
        {
            var profile = session.Settings.Profiles.Current;
            var server = session.Server.Current;
            var known = _effects;
            if (known == null || !ReferenceEquals(known.Profile, profile) || !ReferenceEquals(known.Server, server))
                _effects = known = new FromProfile(profile, server, EffectsOf(profile, server));
            return known.Effects;
        }
    }

    public ReceivedVoiceOptions Voices => OfSettings().Voices;
    public RecordingOptions Recording => OfSettings().Recording;

    public bool TryGetClient(string guid, [MaybeNullWhen(false)] out ClientData client)
    {
        var known = session.Clients.TryGetValue(guid, out var remote);
        client = remote;
        return known;
    }

    private FromSettings OfSettings()
    {
        var settings = session.Settings.Current;
        var known = _fromSettings;
        if (known == null || !ReferenceEquals(known.Settings, settings))
            _fromSettings = known = new FromSettings(settings, VoicesOf(settings), RecordingOf(settings));
        return known;
    }

    internal static RadioEffectOptions EffectsOf(ProfileSettings profile, ServerSettings server)
    {
        return new RadioEffectOptions
        {
            RadioRxStartEffect = profile.RadioRxStartEffect,
            RadioRxEndEffect = profile.RadioRxEndEffect,
            RadioTxStartEffect = profile.RadioTxStartEffect,
            RadioTxEndEffect = profile.RadioTxEndEffect,
            RadioStartSound = profile.RadioStartSound,
            RadioEndSound = profile.RadioEndSound,
            IntercomStartSound = profile.IntercomStartSound,
            IntercomEndSound = profile.IntercomEndSound,
            MidsRadioEffect = profile.MidsRadioEffect,
            EffectsRatio = profile.EffectsRatio,
            RadioEffectsClipping = profile.RadioEffectsClipping,
            PerRadioModelEffects = profile.PerRadioModelEffects,
            RadioEncryptionEffects = profile.RadioEncryptionEffects,
            NatoTone = profile.NatoTone,
            NatoToneVolume = profile.NatoToneVolume,
            HaveQuickTone = profile.HaveQuickTone,
            HaveQuickToneVolume = profile.HaveQuickToneVolume,
            RadioBackgroundNoise = profile.RadioBackgroundNoise,
            NoiseGainDb = profile.NoiseGainDb,
            HfNoiseGainDb = profile.HfNoiseGainDb,
            AmbientCockpitNoise = profile.AmbientCockpitNoise,
            AmbientCockpitNoiseVolume = profile.AmbientCockpitNoiseVolume,
            AmbientCockpitIntercomNoise = profile.AmbientCockpitIntercomNoise,
            Balances = [.. Enumerable.Range(0, Constants.MAX_RADIOS).Select(profile.Balance)],
            RealisticRadioRxInterference = server.RealisticRadioRxInterference
        };
    }

    internal static ReceivedVoiceOptions VoicesOf(ClientSettings settings)
    {
        return new ReceivedVoiceOptions
        {
            IncomingAudioAGC = settings.IncomingAudioAGC,
            IncomingAudioAGCTarget = settings.IncomingAudioAGCTarget,
            IncomingAudioAGCDecrement = settings.IncomingAudioAGCDecrement,
            IncomingAudioAGCLevelMax = settings.IncomingAudioAGCLevelMax,
            IncomingAudioDenoise = settings.IncomingAudioDenoise,
            IncomingAudioDenoiseAttenuation = settings.IncomingAudioDenoiseAttenuation
        };
    }

    internal static RecordingOptions RecordingOf(ClientSettings settings)
    {
        return new RecordingOptions
        {
            RecordAudio = settings.RecordAudio,
            SingleFileMixdown = settings.SingleFileMixdown,
            RecordingQuality = settings.RecordingQuality,
            RecordingFormat = settings.RecordingFormat,
            DisallowedAudioTone = settings.DisallowedAudioTone
        };
    }

    private sealed record FromProfile(ProfileSettings Profile, ServerSettings Server, RadioEffectOptions Effects);

    private sealed record FromSettings(ClientSettings Settings, ReceivedVoiceOptions Voices, RecordingOptions Recording);
}
