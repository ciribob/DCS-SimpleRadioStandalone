using System.Text.Json.Serialization;
using SRS.Protocol.Player;

namespace SRS.Adapters.DCS;

internal struct DCSLOSCheckRequest
{
    [JsonPropertyName("id")] public string id;

    /// <summary>Comes back with the answer.</summary>
    [JsonPropertyName("seq")] public long seq;

    [JsonPropertyName("unitId")] public uint unitId;

    /// <summary>For those that aren't in the game.</summary>
    [JsonPropertyName("position")] public LatLngPosition position;
}
