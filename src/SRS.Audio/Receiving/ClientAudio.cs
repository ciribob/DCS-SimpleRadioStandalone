using SRS.Protocol.Player;

namespace SRS.Audio.Receiving;

/// <summary>A voice packet, and how one of our radios receives it. It stays with its sound until that is mixed.</summary>
internal sealed record ClientAudio
{
    public byte[] EncodedAudio { get; init; }
    public ulong PacketNumber { get; init; }

    /// <summary>Who sent the packet. Somebody else than the speaker if it is retransmitted.</summary>
    public string ClientGuid { get; init; }

    /// <summary>Who speaks.</summary>
    public string OriginalClientGuid { get; init; }

    public uint UnitId { get; init; }
    public Ambient Ambient { get; init; }

    /// <summary>The number of our radio, 0 is the intercom.</summary>
    public int ReceivedRadio { get; init; }

    public double Frequency { get; init; }
    public Modulation Modulation { get; init; }
    public short Encryption { get; init; }

    /// <summary>Otherwise there is only noise.</summary>
    public bool Decryptable { get; init; }

    public float Volume { get; init; }

    /// <summary>Heard on guard.</summary>
    public bool IsSecondary { get; init; }

    public bool NoAudioEffects { get; init; }

    /// <summary>How much of the range is used up: 0 is right beside us, and nothing is left from 1.</summary>
    public double RangeLoss { get; init; }

    /// <summary>0 is a full line of sight, 1 none.</summary>
    public float LineOfSightLoss { get; init; }
}
