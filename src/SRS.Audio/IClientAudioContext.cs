using System;
using SRS.Protocol.Player;

namespace SRS.Audio;

/// <summary>What the audio of one client needs to know about that client and its server, and tells it.</summary>
/// <remarks>Read from audio threads, for every buffer.</remarks>
internal interface IClientAudioContext
{
    // the same object until something in it changes
    RadioEffectOptions Effects { get; }
    ReceivedVoiceOptions Voices { get; }
    RecordingOptions Recording { get; }

    RadioSounds Sounds { get; }

    /// <summary>Finds another client on the server.</summary>
    bool TryGetClient(Guid guid, out ClientData client);

    /// <summary>One of the player's own radios, as it is now.</summary>
    TunedRadio Radio(int radio);

    /// <summary>The player talks, on any radio.</summary>
    bool IsSending { get; }

    /// <summary>Somebody can be understood on a radio.</summary>
    /// <param name="sender">Who sent it.</param>
    void Receiving(int radio, Guid sender, bool onGuard);

    /// <summary>Everything a radio received is played.</summary>
    void ReceivingEnded(int radio);
}

/// <param name="Frequency">In Hz.</param>
/// <param name="Sending">The player talks, and this is the radio they talk on.</param>
/// <param name="AlsoSending">The same, but it is one of the others in a simultaneous transmission.</param>
internal readonly record struct TunedRadio(
    double Frequency,
    Modulation Modulation,
    bool Encrypted,
    string Model,
    bool Sending,
    bool AlsoSending = false);
