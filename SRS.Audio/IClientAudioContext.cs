using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio;

/// <summary>What the audio of one client needs to know about that client and its server.</summary>
/// <remarks>Read from audio threads, for every buffer.</remarks>
public interface IClientAudioContext
{
    ISettingsStore<ClientSettings> Settings { get; }

    /// <summary>The selected profile.</summary>
    ISettingsStore<ProfileSettings> Profile { get; }

    /// <summary>The rules of the server, or the defaults when not connected.</summary>
    ServerSettings Server { get; }

    /// <summary>Finds another client on the server.</summary>
    bool TryGetClient(string guid, out SRClientBase client);
}
