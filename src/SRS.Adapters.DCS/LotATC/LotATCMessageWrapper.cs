using System.Text.Json.Serialization;
namespace SRS.Adapters.DCS.LotATC;

// {"controller":{"altitude":34,"isFlying":false,"latitude":45.03800822794648,"longitude":39.18813534903283}}
internal class LotATCMessageWrapper
{
    [JsonPropertyName("controller")] public LotATCPosition? controller;

    [JsonPropertyName("los")] public LotATCLineOfSightResponse? los;

    //class not struct so we get Nulls
    public class LotATCPosition
    {
        [JsonPropertyName("altitude")] public double altitude;
        [JsonPropertyName("isFlying")] public bool isFlying;
        [JsonPropertyName("latitude")] public double latitude;
        [JsonPropertyName("longitude")] public double longitude;

        // Holds the standard display name of the connected tool (e.g., "LotATC", "DCS Airspace") passed via JSON
        [JsonPropertyName("displayName")] public string? displayName;
    }

    public class LotATCLineOfSightResponse
    {
        [JsonPropertyName("clientId")] public string? clientId;
        [JsonPropertyName("see")] public bool see; //visible
    }
}