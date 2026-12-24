using System.Text.Json.Serialization;
using SRS.Protocol;
using SRS.Radios.State;

namespace SRS.Adapters.DCS;

/// <summary>What the overlay in DCS, flight panels and other programs on this PC are told.</summary>
internal sealed class DCSState
{
    [JsonPropertyName("RadioInfo")] public DCSRadios? Radios { get; init; }

    [JsonPropertyName("RadioSendingState")] public RadioSendingState? Sending { get; init; }

    [JsonPropertyName("RadioReceivingState")] public DCSReceivingState[]? Receiving { get; init; }

    [JsonPropertyName("ClientCountConnected")] public int ClientsConnected { get; init; }

    [JsonPropertyName("TunedClients")] public int[]? TunedClients { get; init; }
}
