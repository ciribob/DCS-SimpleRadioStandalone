using System.Text.Json.Serialization;
using RadioReceivingState = SRS.Protocol.RadioReceivingState;

namespace SRS.Radios.State;

public struct CombinedRadioState
{
    [JsonPropertyName("RadioInfo")] public PlayerRadios RadioInfo;

    [JsonPropertyName("RadioSendingState")] public RadioSendingState RadioSendingState;

    [JsonPropertyName("RadioReceivingState")] public RadioReceivingState[] RadioReceivingState;

    [JsonPropertyName("ClientCountConnected")] public int ClientCountConnected;

    [JsonPropertyName("TunedClients")] public int[] TunedClients;
}
