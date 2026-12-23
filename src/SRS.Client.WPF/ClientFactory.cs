using System.Threading.Tasks;
using SRS.Adapters.DCS;
using SRS.Adapters.DCS.LotATC;
using SRS.Adapters.DCS.VAICOM;
using SRS.Client.Core;
using SRS.Client.ViewModels;
using SRS.Client.WPF.Audio.Utility;
using SRS.Client.WPF.UI;
using SRS.Radios.Presets;
using SRS.Settings;

namespace SRS.Client.WPF;

/// <summary>Puts together the client that this program is: which games it knows, and how it finds presets and speech.</summary>
public static class ClientFactory
{
    public static ISRSClient Create(ClientSettingsStore settings)
    {
        var session = new ClientSession(settings, (session, radio) => new PresetChannelsViewModel(
            session, radio, new FilePresetChannelsStore(settings), new Dialogs()));

        session.NewAircraft += message =>
        {
            if (settings.Current.AutoSelectProfile)
                settings.Profiles.Select(settings.Profiles.NameFor(message.unit, message.seat));
            return Task.CompletedTask;
        };

        return new SRSClient(session, s => new DCSAdapter(s), s => new LotATCAdapter(s), s => new VAICOMAdapter(s),
            s => new UDPCommandListener(s), s => new WebSocketCommandListener(s, LotATCAdapter.PortFor))
        {
            VoiceDetector = () => new WebRtcVoiceDetector()
        };
    }
}
