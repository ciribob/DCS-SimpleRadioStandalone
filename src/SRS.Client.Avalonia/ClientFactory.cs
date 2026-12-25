using System;
using SRS.Adapters.DCS;
using SRS.Adapters.DCS.LotATC;
using SRS.Adapters.DCS.VAICOM;
using SRS.Client.Core;
using SRS.Client.WPF.Audio.Utility;
using SRS.Settings;

namespace SRS.Client.Avalonia;

/// <summary>Puts together the client that this program is: which games it knows, and how it notices speech.</summary>
public static class ClientFactory
{
    public static ISRSClient Create(ClientSettingsStore settings)
    {
        return new SRSClient(new ClientSession(settings), s => new DCSAdapter(s), s => new LotATCAdapter(s), s => new VAICOMAdapter(s),
            s => new UDPCommandListener(s), s => new WebSocketCommandListener(s, LotATCAdapter.PortFor))
        {
            VoiceDetector = OperatingSystem.IsWindows() ? () => new WebRtcVoiceDetector() : null
        };
    }
}
