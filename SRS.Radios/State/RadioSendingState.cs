using System.Text.Json.Serialization;

namespace SRS.Radios.State;

public class RadioSendingState
{
    [JsonIgnore] public long LastSentAt { get; set; }

    [JsonPropertyName("IsSending")] public bool IsSending { get; set; }

    [JsonPropertyName("SendingOn")] public int SendingOn { get; set; }

    [JsonPropertyName("IsEncrypted")] public int IsEncrypted { get; set; }
}