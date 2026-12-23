using System.Text.Json.Serialization;
namespace SRS.Adapters.DCS.VAICOM;

public class VAICOMMessageWrapper
{
    [JsonPropertyName("InhibitTX")] public bool InhibitTX;
    [JsonPropertyName("MessageType")] public int MessageType; //1 is InhibitTX
}