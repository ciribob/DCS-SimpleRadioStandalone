using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI;
using SRS.Adapters.DCS;
using SRS.Adapters.DCS.LotATC;
using SRS.Adapters.DCS.VAICOM;
using SRS.Client.Core;
using SRS.Client.ViewModels;
using SRS.Radios.Presets;
using SRS.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

/// <summary>This program is one client. Everything about it is in the session; this links it to the windows.</summary>
public static class CurrentClient
{
    static CurrentClient()
    {
        Session = new ClientSession(CurrentSettings.Store, (session, radio) => new PresetChannelsViewModel(
            session, radio, new FilePresetChannelsStore(session.Settings), new Dialogs()));
        Client = new SRSClient(Session, session => new DCSAdapter(session), session => new LotATCAdapter(session),
            session => new VAICOMAdapter(session), session => new UDPCommandListener(session),
            session => new WebSocketCommandListener(session, LotATCAdapter.PortFor))
        {
            VoiceDetector = () => new WebRtcVoiceDetector()
        };
        Presets = Session.Presets.Cast<PresetChannelsViewModel>().ToList();

        Session.NewAircraft += message =>
        {
            var profiles = Session.Settings.Profiles;
            if (Session.Settings.Current.AutoSelectProfile)
                profiles.Select(profiles.NameFor(message.unit, message.seat));
            return Task.CompletedTask;
        };
    }

    public static ClientSession Session { get; }

    /// <summary>Connects the session to servers.</summary>
    public static ISRSClient Client { get; }

    /// <summary>The presets of each radio, starting with radio 1.</summary>
    public static IReadOnlyList<PresetChannelsViewModel> Presets { get; }
}