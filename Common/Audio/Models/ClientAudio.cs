using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;

public class ClientAudio
{
    public byte[] EncodedAudio { get; set; }
    public Guid ClientGuid { get; set; }
    public long ReceiveTime { get; set; }
    public int ReceivedRadio { get; set; }
    public double Frequency { get; set; }
    public short Modulation { get; set; }
    public float Volume { get; set; }
    public uint UnitId { get; set; }
    public short Encryption { get; set; }
    public bool Decryptable { get; set; }
    public RadioReceivingState RadioReceivingState { get; set; }
    public double RecevingPower { get; set; }
    public float LineOfSightLoss { get; set; }
    public ulong PacketNumber { get; set; }
    public Guid OriginalClientGuid { get; set; }
    public bool IsSecondary { get; set; }
    public bool NoAudioEffects { get; set; }
    public Ambient Ambient { get; set; }
}