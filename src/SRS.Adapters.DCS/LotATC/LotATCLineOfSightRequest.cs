using System.Text.Json.Serialization;
namespace SRS.Adapters.DCS.LotATC;

internal struct LotATCLineOfSightRequest
{
    //{ "long1": 39.00, "lat1": 42.00, "alt1": 10, "long2": 40.00, "lat2": 44.00, "alt2": 1600, "clientId":"SOME_ID" }
    [JsonPropertyName("long1")] public double long1;
    [JsonPropertyName("lat1")] public double lat1;
    [JsonPropertyName("alt1")] public double alt1;

    [JsonPropertyName("lat2")] public double lat2;
    [JsonPropertyName("long2")] public double long2;
    [JsonPropertyName("alt2")] public double alt2;

    [JsonPropertyName("clientId")] public string clientId;
}