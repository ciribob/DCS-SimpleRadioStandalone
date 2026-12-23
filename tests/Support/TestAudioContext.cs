using System.Collections.Generic;
using SRS.Audio;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Tests.Support;

public sealed class TestAudioContext : IClientAudioContext
{
    private static readonly RadioSounds Shared = new(); // they take a while to load

    public TestAudioContext(ProfileSettings profile = null)
    {
        Profile = new MemorySettings<ProfileSettings>(profile ?? new ProfileSettings());
    }

    public Dictionary<string, ClientData> Clients { get; } = new();
    public ISettingsStore<ClientSettings> Settings { get; } = new MemorySettings<ClientSettings>(new ClientSettings());
    public ISettingsStore<ProfileSettings> Profile { get; }
    public ServerSettings Server { get; set; } = new();
    public RadioSounds Sounds => Shared;

    public bool TryGetClient(string guid, out ClientData client)
    {
        return Clients.TryGetValue(guid, out client);
    }
}
