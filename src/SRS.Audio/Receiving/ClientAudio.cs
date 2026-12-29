using System;
using SRS.Protocol.Player;

namespace SRS.Audio.Receiving;

/// <summary>A voice packet, and which of our radios receive it.</summary>
internal sealed record ClientAudio
{
    public byte[] EncodedAudio { get; init; }
    public ulong PacketNumber { get; init; }

    /// <summary>Who sent the packet. Somebody else than the speaker if it is retransmitted.</summary>
    public Guid ClientGuid { get; init; }

    /// <summary>Who speaks.</summary>
    public Guid OriginalClientGuid { get; init; }

    public uint UnitId { get; init; }
    public Ambient Ambient { get; init; }
    public ClientAudioReceiver[] Receivers { get; init; }
}

/// <summary>How one of our radios receives a voice.</summary>
internal sealed record ClientAudioReceiver
{
    /// <summary>The number of our radio, 0 is the intercom.</summary>
    public int ReceivedRadio { get; init; }

    public double Frequency { get; init; }
    public Modulation Modulation { get; init; }
    public short Encryption { get; init; }
    public bool HasEncryption => Encryption > 0;

    /// <summary>Otherwise there is only noise.</summary>
    public bool Decryptable { get; init; }

    public float Volume { get; init; }

    /// <summary>Heard on guard.</summary>
    public bool IsSecondary { get; init; }

    public bool NoAudioEffects { get; init; }

    /// <summary>How strong the signal is. Infinite where that doesn't matter, such as on the intercom.</summary>
    public double ReceivedPowerDbm { get; init; } = double.PositiveInfinity;
}
