using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;

/// <summary>The audio context of a program that is one client: the singletons.</summary>
public sealed class ConnectedAudioContext : IClientAudioContext
{
    public ISettingsStore<ClientSettings> Settings => ClientSettingsStore.Instance;
    public ISettingsStore<ProfileSettings> Profile => ClientSettingsStore.Instance.Profiles;
    public ServerSettings Server => CurrentServer.Settings.Current;

    public bool TryGetClient(string guid, out SRClientBase client)
    {
        return CurrentServer.Clients.TryGetValue(guid, out client);
    }
}
