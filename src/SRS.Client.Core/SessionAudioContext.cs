using System;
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

    public bool TryGetClient(Guid guid, [MaybeNullWhen(false)] out ClientData client)
    {
        var known = session.Clients.TryGetValue(guid, out var remote);
        client = remote;
        return known;
    }

    public bool IsSending => session.Player.Sending.IsSending;

    public TunedRadio Radio(int radio)
    {
        var radios = session.Player.Radios;
        var tuned = radios.radios[radio];
        var sending = session.Player.Sending;
        var selected = sending.SendingOn == radio;
        return new TunedRadio(tuned.freq, tuned.modulation, tuned.enc, tuned.model,
            sending.IsSending && selected,
            sending.IsSending && !selected && radios.simultaneousTransmission && tuned.simul);
    }

    public void Receiving(int radio, Guid sender, bool onGuard)
    {
        var showName = session.Server.Current.ShowTransmitterName && session.Settings.Current.ShowTransmitterName;
        session.Player.Receiving[radio] = new RadioReceivingState
        {
            ReceivedOn = radio,
            IsSecondary = onGuard,
            LastReceivedAt = MonotonicClock.Ticks,
            Sender = sender,
            SentBy = showName && TryGetClient(sender, out var client) ? client.Name : ""
        };
    }

    public void ReceivingEnded(int radio)
    {
        if (session.Player.Receiving[radio] is not { IsReceiving: true } heard) return;
        session.Player.Receiving[radio] = new RadioReceivingState
        {
            ReceivedOn = radio,
            IsSecondary = heard.IsSecondary,
            LastReceivedAt = heard.LastReceivedAt,
            Sender = heard.Sender,
            SentBy = heard.SentBy,
            HasEnded = true
        };
    }

    private FromSettings OfSettings()
    {
        var settings = session.Settings.Current;
        var known = _fromSettings;
        if (known == null || !ReferenceEquals(known.Settings, settings))
            _fromSettings = known = new FromSettings(settings, VoicesOf(settings), RecordingOf(settings));
        return known;
    }

    internal static RadioEffectOptions EffectsOf(ProfileSettings profile, ServerRules server)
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
            IncomingAudioAGCLevelMax = settings.IncomingAudioAGCLevelMax
        };
    }

    internal static RecordingOptions RecordingOf(ClientSettings settings)
    {
        return new RecordingOptions
        {
            RecordAudio = settings.RecordAudio,
            SingleFileMixdown = settings.SingleFileMixdown,
            RecordingFormat = settings.RecordingFormat,
            DisallowedAudioTone = settings.DisallowedAudioTone
        };
    }

    private sealed record FromProfile(ProfileSettings Profile, ServerRules Server, RadioEffectOptions Effects);

    private sealed record FromSettings(ClientSettings Settings, ReceivedVoiceOptions Voices, RecordingOptions Recording);
}
