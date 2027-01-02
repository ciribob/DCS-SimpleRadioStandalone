using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using SRS.Protocol.Player;

namespace SRS.Protocol.Tests;

/// <summary>
///     Lists every name that a class has as JSON, in order, with what kind of value it is and whether it is read and
///     written. It doesn't say what the classes are called, so renaming one changes nothing here.
/// </summary>
public static class WireNames
{
    private static readonly JsonSerializerOptions Json = new()
        { IncludeFields = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    public static string Of(string name, Type type, bool requirePinned = false)
    {
        var lines = new StringBuilder();
        Add(lines, name, type, [], requirePinned);
        return lines.ToString();
    }

    private static void Add(StringBuilder lines, string path, Type type, IReadOnlyList<Type> parents,
        bool requirePinned)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (typeof(IDictionary).IsAssignableFrom(type) || type == typeof(string) || type == typeof(Guid) || type.IsPrimitive)
        {
            lines.Append(path).Append(": ").Append(typeof(IDictionary).IsAssignableFrom(type) ? "any names" : type.Name)
                .Append('\n');
            return;
        }

        if (type.IsEnum)
        {
            // enums travel as numbers. Their names are not on the wire, but what a number means is
            lines.Append(path).Append(": ").AppendJoin(", ",
                Enum.GetValues(type).Cast<object>().Select(x => $"{Convert.ToInt64(x)}={x}")).Append('\n');
            return;
        }

        if (typeof(IEnumerable).IsAssignableFrom(type))
        {
            Add(lines, path + "[]", type.IsArray ? type.GetElementType()! : type.GetGenericArguments()[0], parents, requirePinned);
            return;
        }

        if (type == typeof(Ambient))
        {
            // it has its own way to become JSON
            var written = JsonSerializer.SerializeToElement(new Ambient { abType = "uh1", GainOffsetDB = 1 });
            foreach (var property in written.EnumerateObject())
                lines.Append($"{path}.{property.Name}: {property.Value.ValueKind}\n");
            return;
        }

        if (parents.Contains(type)) return;
        foreach (var property in Json.GetTypeInfo(type).Properties)
        {
            if (property.Get == null && property.Set == null) continue; // [JsonIgnore]
            if (requirePinned && property.AttributeProvider?.IsDefined(typeof(JsonPropertyNameAttribute), true) != true)
                throw new InvalidOperationException($"{type.Name}: {property.Name} has no [JsonPropertyName]");
            var only = property.Set == null ? " (only written)" : property.Get == null ? " (only read)" : "";
            Add(lines, $"{path}.{property.Name}{only}", property.PropertyType, [..parents, type], requirePinned);
        }
    }
}
