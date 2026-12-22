using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.LotATC;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.VAICOM;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow.PresetChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

/// <summary>This program is one client. Everything about it is in the session; this links it to the windows.</summary>
public static class CurrentClient
{
    static CurrentClient()
    {
        Session = new ClientSession(ClientSettingsStore.Instance, (session, radio) => new PresetChannelsViewModel(
            new FilePresetChannelsStore(session.Settings), radio, session.Player, session.Controls, session.Server));
        Client = new SRSClient(Session, session => new DCSAdapter(session), session => new LotATCAdapter(session),
            session => new VAICOMAdapter(session), session => new UDPCommandListener(session))
        {
            VoiceDetector = () => new WebRtcVoiceDetector()
        };
        Presets = Session.Presets.Cast<PresetChannelsViewModel>().ToList();

        Session.Server.Updated += () =>
            EventBus.Instance.PublishOnBackgroundThreadAsync(new ServerSettingsUpdatedMessage());
        Session.NewAircraft += async message =>
        {
            if (Session.Settings.Current.AutoSelectProfile)
                await EventBus.Instance.PublishOnUIThreadAsync(new NewUnitEnteredMessage
                    { Unit = message.unit, Seat = message.seat });
        };
    }

    public static ClientSession Session { get; }

    /// <summary>Connects the session to servers.</summary>
    public static ISRSClient Client { get; }

    /// <summary>The presets of each radio, starting with radio 1.</summary>
    public static IReadOnlyList<PresetChannelsViewModel> Presets { get; }

    /// <summary>The last connection failed or was lost, rather than ended by the user.</summary>
    public static bool IsConnectionErrored { get; set; }
}