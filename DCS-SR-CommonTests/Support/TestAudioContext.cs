using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;

public sealed class TestAudioContext : IClientAudioContext
{
    public TestAudioContext(ProfileSettings profile = null)
    {
        Profile = new MemorySettings<ProfileSettings>(profile ?? new ProfileSettings());
    }

    public Dictionary<string, SRClientBase> Clients { get; } = new();
    public ISettingsStore<ClientSettings> Settings { get; } = new MemorySettings<ClientSettings>(new ClientSettings());
    public ISettingsStore<ProfileSettings> Profile { get; }
    public ServerSettings Server { get; set; } = new();

    public bool TryGetClient(string guid, out SRClientBase client)
    {
        return Clients.TryGetValue(guid, out client);
    }
}
