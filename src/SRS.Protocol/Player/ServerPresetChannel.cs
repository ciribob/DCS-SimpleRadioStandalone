using System.Text.Json.Serialization;
namespace SRS.Protocol.Player;

public class ServerPresetChannel
{
    [JsonPropertyName("Name")] public string Name { get; set; } = "";
    [JsonPropertyName("Frequency")] public double Frequency { get; set; }
}