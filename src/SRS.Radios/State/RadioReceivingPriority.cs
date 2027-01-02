using SRS.Protocol;

namespace SRS.Radios.State;

public class RadioReceivingPriority
{
    public bool Decryptable;
    public byte Encryption;
    public double Frequency;
    public short Modulation;

    /// <summary>Infinite where it doesn't matter, such as on the intercom.</summary>
    public double ReceivedPowerDbm;

    public required Radio ReceivingRadio;

    public required RadioReceivingState ReceivingState;
}
