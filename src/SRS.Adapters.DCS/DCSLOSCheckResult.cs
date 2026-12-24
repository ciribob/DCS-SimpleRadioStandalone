using System.Text.Json.Serialization;
namespace SRS.Adapters.DCS;

internal struct DCSLOSCheckResult
{
    [JsonPropertyName("id")] public string id;
    [JsonPropertyName("los")] public float los;

    public override string ToString()
    {
        return $"[id {id} LOS {los}]";
    }
}