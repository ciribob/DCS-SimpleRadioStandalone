using System.Diagnostics.CodeAnalysis;
using SRS.Audio;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Client.Core;

/// <summary>What the audio code needs to know about a client.</summary>
internal sealed class SessionAudioContext(ClientSession session) : IClientAudioContext
{
    public ISettingsStore<ClientSettings> Settings => session.Settings;
    public ISettingsStore<ProfileSettings> Profile => session.Settings.Profiles;
    public ServerSettings Server => session.Server.Current;
    public RadioSounds Sounds => session.Sounds;

    public bool TryGetClient(string guid, [MaybeNullWhen(false)] out ClientData client)
    {
        var known = session.Clients.TryGetValue(guid, out var remote);
        client = remote;
        return known;
    }
}