using System.Text.Json.Serialization;
namespace SRS.Adapters.DCS;

public struct DCSLosCheckResult
{
    [JsonPropertyName("id")] public string id;
    [JsonPropertyName("los")] public float los;

    public override string ToString()
    {
        return $"[id {id} LOS {los}]";
    }
}