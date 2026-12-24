using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using System;
using System.Buffers;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;

public class JitterBufferAudio
{
    public float[] Audio { get; init; }

    public ulong PacketNumber { get; init; }

    public int ReceivedRadio { get; init; }

    public Modulation Modulation { get; init; }

    public bool Decryptable { get; init; }

    public float Volume { get; init; }
    public bool IsSecondary { get; init; }

    public double Frequency { get; init; }
    public bool NoAudioEffects { get; init; }

    public Guid Guid { get; init; }
    public Guid OriginalClientGuid { get; init; }
    public short Encryption { get; init; }
    public double ReceivingPower { get; init; }
    public float LineOfSightLoss { get; init; }
    public Ambient Ambient { get; init; }
}