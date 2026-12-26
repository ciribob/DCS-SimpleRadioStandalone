using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using SRS.Protocol;

namespace SRS.Adapters.DCS;

/// <summary>What a radio receives, as other programs are told.</summary>
internal sealed class DCSReceivingState
{
    /// <summary>Ticks of the local time, which other programs can compare with their own. 0 is never.</summary>
    [JsonPropertyName("LastReceivedAt")] public long LastReceivedAt { get; init; }

    [JsonPropertyName("IsSecondary")] public bool IsSecondary { get; init; }
    [JsonPropertyName("IsSimultaneous")] public bool IsSimultaneous { get; init; }
    [JsonPropertyName("ReceivedOn")] public int ReceivedOn { get; init; }

    [JsonPropertyName("PlayedEndOfTransmission")] public bool PlayedEndOfTransmission { get; init; }

    [JsonPropertyName("SentBy")] public string? SentBy { get; init; }

    [JsonPropertyName("IsReceiving")] public bool IsReceiving { get; private init; }

    [return: NotNullIfNotNull(nameof(state))]
    public static DCSReceivingState? From(RadioReceivingState? state, DateTime now)
    {
        return state == null
            ? null
            : new DCSReceivingState
            {
                // SRS itself measures with a clock that never jumps
                LastReceivedAt = state.LastReceivedAt <= 0
                    ? state.LastReceivedAt
                    : now.Ticks - (MonotonicClock.Ticks - state.LastReceivedAt),
                IsSecondary = state.IsSecondary,
                IsSimultaneous = state.IsSimultaneous,
                ReceivedOn = state.ReceivedOn,
                PlayedEndOfTransmission = state.PlayedEndOfTransmission,
                SentBy = state.SentBy,
                IsReceiving = state.IsReceiving
            };
    }
}
