using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>What the audio code needs to know about a client.</summary>
public sealed class SessionAudioContext(ClientSession session) : IClientAudioContext
{
    public ISettingsStore<ClientSettings> Settings => session.Settings;
    public ISettingsStore<ProfileSettings> Profile => session.Settings.Profiles;
    public ServerSettings Server => session.Server.Current;

    public bool TryGetClient(string guid, out SRClientBase client)
    {
        return session.Clients.TryGetValue(guid, out client);
    }
}