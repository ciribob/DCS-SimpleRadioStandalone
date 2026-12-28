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

    /// <summary>The id of the client that sent it.</summary>
    [JsonIgnore] public string? Sender { get; init; }

    /// <summary>Everything that was received is played.</summary>
    [JsonIgnore] public bool HasEnded { get; init; }

    [JsonPropertyName("IsReceiving")] public bool IsReceiving => !HasEnded && TimeSpan.FromTicks(MonotonicClock.Ticks - LastReceivedAt).TotalMilliseconds < 350;

    public static RadioReceivingState Now(int radio, bool onGuard)
    {
        return new RadioReceivingState
            { ReceivedOn = radio, IsSecondary = onGuard, LastReceivedAt = MonotonicClock.Ticks };
    }
}