using RadioReceivingState = SRS.Protocol.RadioReceivingState;

namespace SRS.Radios.State;

public struct CombinedRadioState
{
    public PlayerRadioInfo RadioInfo;

    public RadioSendingState RadioSendingState;

    public RadioReceivingState[] RadioReceivingState;

    public int ClientCountConnected;

    public int[] TunedClients;
}
