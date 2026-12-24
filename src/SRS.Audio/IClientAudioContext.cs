using SRS.Protocol.Player;

namespace SRS.Audio;

/// <summary>What the audio of one client needs to know about that client and its server.</summary>
/// <remarks>Read from audio threads, for every buffer.</remarks>
internal interface IClientAudioContext
{
    // the same object until something in it changes
    RadioEffectOptions Effects { get; }
    ReceivedVoiceOptions Voices { get; }
    RecordingOptions Recording { get; }

    RadioSounds Sounds { get; }

    /// <summary>Finds another client on the server.</summary>
    bool TryGetClient(string guid, out ClientData client);
}
