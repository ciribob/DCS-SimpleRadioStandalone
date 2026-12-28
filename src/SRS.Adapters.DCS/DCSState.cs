using System.Collections.Generic;
using System.Text.Json.Serialization;
using SRS.Protocol;
using SRS.Radios.State;

namespace SRS.Adapters.DCS;

/// <summary>What the overlay in DCS, flight panels and other programs on this PC are told.</summary>
internal sealed class DCSState
{
    [JsonPropertyName("RadioInfo")] public DCSRadios? Radios { get; init; }

    // until 2.5.0.0 this and the next were the only way to know. Flight panel programs still use them; the overlay in DCS
    // looks at each of the radios
    [JsonPropertyName("RadioSendingState")] public RadioSendingState? Sending { get; init; }

    [JsonPropertyName("RadioReceivingState")] public DCSReceivingState[]? Receiving { get; init; }

    [JsonPropertyName("ClientCountConnected")] public int ClientsConnected { get; init; }

    [JsonPropertyName("TunedClients")] public int[]? TunedClients { get; init; }

    /// <summary>The names of those who are heard, by their id. Empty if the user or the server doesn't want them shown.</summary>
    [JsonPropertyName("TransmitterNames")] public Dictionary<string, string> TransmitterNames { get; init; } = [];
}
