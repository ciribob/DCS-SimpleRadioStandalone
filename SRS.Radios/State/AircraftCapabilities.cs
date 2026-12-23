using System.Text.Json.Serialization;
namespace SRS.Radios.State;

public struct AircraftCapabilities
{
    [JsonPropertyName("dcsPtt")] public bool dcsPtt;

    [JsonPropertyName("dcsIFF")] public bool dcsIFF;

    [JsonPropertyName("dcsRadioSwitch")] public bool dcsRadioSwitch;

    [JsonPropertyName("intercomHotMic")] public bool intercomHotMic;

    [JsonPropertyName("desc")] public string desc;
}
