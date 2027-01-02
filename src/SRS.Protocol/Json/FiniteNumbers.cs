using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SRS.Protocol.Json;

/// <summary>
///     Refuses numbers too big to handle, such as 1e999. They would be read as infinity, which can't be written: a server
///     that kept one could no longer send its list of clients.
/// </summary>
internal sealed class FiniteDouble : JsonConverter<double>
{
    public override double Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var value = reader.GetDouble();
        return double.IsFinite(value) ? value : throw new JsonException("Number out of range");
    }

    public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value);
    }
}

/// <inheritdoc cref="FiniteDouble" />
internal sealed class FiniteFloat : JsonConverter<float>
{
    public override float Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var value = reader.GetSingle();
        return float.IsFinite(value) ? value : throw new JsonException("Number out of range");
    }

    public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value);
    }
}
