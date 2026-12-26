using System;
using System.Text.Json.Serialization;
using SRS.Protocol.Player;

namespace SRS.Radios.State;

public class PlayerSideInfo
{
    [JsonPropertyName("name")] public string name = "";
    [JsonPropertyName("seat")] public int seat; // 0 is front / normal - 1 is back seat
    [JsonPropertyName("side")] public int side;

    [JsonPropertyName("LngLngPosition")] public LatLngPosition LngLngPosition { get; set; } = new();

    public override bool Equals(object? obj)
    {
        if (obj == null) return false;

        return obj is PlayerSideInfo info &&
               name == info.name &&
               side == info.side &&
               seat == info.seat;
    }

    public override int GetHashCode() => HashCode.Combine(name, side, seat);

    public void Reset()
    {
        name = "";
        side = 0;
        seat = 0;
        LngLngPosition = new LatLngPosition();
    }
}
