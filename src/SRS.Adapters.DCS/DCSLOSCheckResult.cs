using System;
using System.Text.Json.Serialization;
using SRS.Protocol.Player;

namespace SRS.Adapters.DCS;

internal struct DCSLOSCheckResult
{
    [JsonPropertyName("id")] public string id;
    [JsonPropertyName("seq")] public long seq;
    [JsonPropertyName("clear")] public bool clear;

    // only if it isn't clear
    [JsonPropertyName("edge")] public double edge;
    [JsonPropertyName("myHeight")] public double myHeight;
    [JsonPropertyName("otherHeight")] public double otherHeight;

    [JsonPropertyName("seaShare")] public double seaShare;
    [JsonPropertyName("myPosition")] public LatLngPosition? myPosition;
    [JsonPropertyName("theirPosition")] public LatLngPosition? theirPosition;

    public readonly TerrainLineOfSight ToTerrain()
    {
        var sea = double.IsFinite(seaShare) ? Math.Clamp(seaShare, 0, 1) : 0;
        return new TerrainLineOfSight(clear ? null : new GroundPath(edge, myHeight, otherHeight, sea), sea, myPosition, theirPosition);
    }

    public override readonly string ToString()
    {
        return $"[id {id} seq {seq} clear {clear}]";
    }
}
