using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SRS.Adapters.DCS;

/// <summary>What the overlay in DCS, flight panels and other programs on this PC are told.</summary>
internal sealed class DCSState
{
    [JsonPropertyName("RadioInfo")] public DCSRadios? Radios { get; init; }

    [JsonPropertyName("ClientCountConnected")] public int ClientsConnected { get; init; }

    [JsonPropertyName("TunedClients")] public int[]? TunedClients { get; init; }

    /// <summary>The names of those who are heard, by their id. Empty if the user or the server doesn't want them shown.</summary>
    [JsonPropertyName("TransmitterNames")] public Dictionary<Guid, string> TransmitterNames { get; init; } = [];
}
