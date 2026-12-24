using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Audio.Receiving;

internal class ClientAudio
{
    public byte[] EncodedAudio { get; set; }
    public string ClientGuid { get; set; }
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
    public string OriginalClientGuid { get; set; }
    public bool IsSecondary { get; set; }
    public bool NoAudioEffects { get; set; }
    public Ambient Ambient { get; set; }
}