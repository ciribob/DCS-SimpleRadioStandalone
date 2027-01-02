using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SRS.Protocol.Player;

/// <summary>Writes the volume for older clients beside the offset in dB, and reads either.</summary>
internal sealed class AmbientJsonConverter : JsonConverter<Ambient>
{
    private const string TypeName = "abType";
    private const string Volume = "vol";
    private const string GainOffset = "gainOffsetdB";

    public override Ambient? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;

        return new Ambient
        {
            abType = root.TryGetProperty(TypeName, out var type) && type.ValueKind == JsonValueKind.String ? type.GetString()! : "",
            // the offset counts if there are both, whatever their order
            GainOffsetDB = Number(root, GainOffset) is { } gain && float.IsFinite(gain) ? gain
                : Number(root, Volume) is { } volume ? Ambient.FromLegacyVolume(volume)
                : null
        };
    }

    public override void Write(Utf8JsonWriter writer, Ambient value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString(TypeName, value.abType ?? "");
        writer.WriteNumber(Volume, value.GainOffsetDB is { } offset ? Ambient.ToLegacyVolume(offset) : 0f);
        if (value.GainOffsetDB is { } gain) writer.WriteNumber(GainOffset, gain);
        writer.WriteEndObject();
    }

    private static float? Number(JsonElement from, string name)
    {
        return from.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
               value.TryGetSingle(out var number)
            ? number
            : null;
    }
}
