using System;
using System.Text.Json.Serialization;

namespace SRS.Protocol;

public class RadioReceivingState
{
    [JsonPropertyName("LastReceivedAt")] public long LastReceivedAt { get; set; }

    [JsonPropertyName("IsSecondary")] public bool IsSecondary { get; set; }
    [JsonPropertyName("IsSimultaneous")] public bool IsSimultaneous { get; set; }
    [JsonPropertyName("ReceivedOn")] public int ReceivedOn { get; set; }

    [JsonPropertyName("PlayedEndOfTransmission")] public bool PlayedEndOfTransmission { get; set; }

    [JsonPropertyName("SentBy")] public string? SentBy { get; set; }

    [JsonPropertyName("IsReceiving")] public bool IsReceiving => TimeSpan.FromTicks(MonotonicClock.Ticks - LastReceivedAt).TotalMilliseconds < 350;

    public static RadioReceivingState Now(int radio, bool onGuard)
    {
        return new RadioReceivingState
            { ReceivedOn = radio, IsSecondary = onGuard, LastReceivedAt = MonotonicClock.Ticks };
    }
}