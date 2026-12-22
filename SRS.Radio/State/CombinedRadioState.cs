using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.Models;
using RadioReceivingState = Ciribob.DCS.SimpleRadio.Standalone.Common.Models.RadioReceivingState;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.State;

public struct CombinedRadioState
{
    public PlayerRadioInfo RadioInfo;

    public RadioSendingState RadioSendingState;

    public RadioReceivingState[] RadioReceivingState;

    public int ClientCountConnected;

    public int[] TunedClients;
}
