using System.Text.Json.Serialization;
namespace SRS.Adapters.DCS;

public struct DCSLosCheckRequest
{
    [JsonPropertyName("id")] public string id;
    [JsonPropertyName("lat")] public double lat;
    [JsonPropertyName("lng")] public double lng;
    [JsonPropertyName("alt")] public double alt;
}