using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

public sealed class AmbientJsonConverter : JsonConverter<Ambient>
{
    public override Ambient Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
            return null;

        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        var ambient = new Ambient
        {
            GainOffsetDB = null
        };

        if (root.TryGetProperty("abType", out var abType) && abType.ValueKind == JsonValueKind.String)
            ambient.abType = abType.GetString() ?? "";

        // The dB field takes precedence over the legacy linear volume regardless of JSON property order.
        if (root.TryGetProperty("gainOffsetdB", out var gainOffset) &&
            gainOffset.ValueKind == JsonValueKind.Number &&
            gainOffset.TryGetSingle(out var gainOffsetDb) &&
            float.IsFinite(gainOffsetDb))
        {
            ambient.GainOffsetDB = gainOffsetDb;
            return ambient;
        }

        if (root.TryGetProperty("vol", out var volume) &&
            volume.ValueKind == JsonValueKind.Number &&
            volume.TryGetSingle(out var legacyVolume))
        {
            ambient.GainOffsetDB = Ambient.FromLegacyVolume(legacyVolume);
        }

        return ambient;
    }

    public override void Write(Utf8JsonWriter writer, Ambient value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("abType", value.abType ?? "");

        if (value.GainOffsetDB.HasValue)
        {
            var gainOffsetDb = value.GainOffsetDB.Value;
            writer.WriteNumber("vol", Ambient.ToLegacyVolume(gainOffsetDb));
            writer.WriteNumber("gainOffsetdB", gainOffsetDb);
        }
        else
        {
            writer.WriteNumber("vol", 0f);
        }

        writer.WriteEndObject();
    }
}
