using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using SRS.Protocol.Player;

namespace SRS.Protocol;

/// <summary>What the server tells other programs, such as LotATC, about its clients.</summary>
public struct ClientListExport
{
    private static readonly JsonTypeInfo<ClientListExport> Info =
        (JsonTypeInfo<ClientListExport>)new JsonSerializerOptions
        {
            TypeInfoResolver = NetworkMessage.WithoutLocalProperties,
            IncludeFields = true
        }.GetTypeInfo(typeof(ClientListExport));

    [JsonPropertyName("Clients")] public ICollection<SRClientBase> Clients { get; set; }

    [JsonPropertyName("ServerVersion")] public string ServerVersion { get; set; }

    public readonly string Encode()
    {
        return JsonSerializer.Serialize(this, Info) + "\n";
    }
}
