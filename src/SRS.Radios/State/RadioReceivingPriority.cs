using SRS.Protocol;

namespace SRS.Radios.State;

public class RadioReceivingPriority
{
    public bool Decryptable;
    public byte Encryption;
    public double Frequency;
    public float LineOfSightLoss;
    public short Modulation;
    public double ReceivingPowerLossPercent;
    public required Radio ReceivingRadio;

    public required RadioReceivingState ReceivingState;
}
