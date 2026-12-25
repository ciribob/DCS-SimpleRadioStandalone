using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
public record struct TransmissionDescriptor
{
    public int ReceivedRadio { get; internal init; }
    public Modulation Modulation { get; internal init; }
    public bool Decryptable { get; internal init; }
    public short Encryption { get; internal init; }
    public float Volume { get; internal init; }
    public bool IsSecondary { get; internal init; }
    public double Frequency { get; internal init; }
    public bool NoAudioEffects { get; internal init; }
    public Guid Guid { get; internal init; }
    public Guid OriginalClientGuid { get; internal init; }
    public double ReceivingPower { get; internal init; }
    public float LineOfSightLoss { get; internal init; }
    public Ambient Ambient { get; internal init; }

    public bool HasEncryption => Encryption > 0;
}
