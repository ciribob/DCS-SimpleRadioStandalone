using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;

public class ClientAudioReceiver
{
    public int ReceivedRadio { get; set; }
    public double Frequency { get; set; }
    public Modulation Modulation { get; set; }
    public float Volume { get; set; }
    public short Encryption { get; set; }
    public bool Decryptable { get; set; }
    public double ReceivingPower { get; set; }
    public float LineOfSightLoss { get; set; }
    public bool IsSecondary { get; set; }
    public bool NoAudioEffects { get; set; }
    public bool HasEncryption => Encryption > 0;
}

public class ClientAudio
{
    public byte[] EncodedAudio { get; set; }
    public Guid ClientGuid { get; set; }
    public long ReceiveTime { get; set; }
    public ulong PacketNumber { get; set; }
    public Guid OriginalClientGuid { get; set; }
    public Ambient Ambient { get; set; }
    public uint UnitId { get; set; }
    public ClientAudioReceiver[] Receivers { get; set; }
}