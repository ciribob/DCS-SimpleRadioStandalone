using System;
using System.Text.Json.Serialization;

namespace SRS.Protocol.Player;

public class Ambient
{
    //  public float pitch = 1.0f;
    [JsonPropertyName("abType")] public string abType = "";
    [JsonPropertyName("vol")] public float vol = 0.15f;

    public override bool Equals(object? obj)
    {
        if (obj == null || GetType() != obj.GetType())
            return false;

        var compare = (Ambient)obj;

        if (vol != compare.vol) return false;

        if (abType != compare.abType) return false;

        return true;
    }

    // https://stackoverflow.com/a/61730200
    public override int GetHashCode() => HashCode.Combine(vol, abType);

    public Ambient Copy()
    {
        return new Ambient
        {
            vol = vol,
            abType = abType
        };
    }
}