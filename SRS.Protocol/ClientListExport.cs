using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Models;

/// <summary>What the server tells other programs, such as LotATC, about its clients.</summary>
public struct ClientListExport
{
    private static readonly JsonTypeInfo<ClientListExport> Info =
        (JsonTypeInfo<ClientListExport>)new JsonSerializerOptions
        {
            TypeInfoResolver = NetworkMessage.WithoutLocalProperties,
            IncludeFields = true
        }.GetTypeInfo(typeof(ClientListExport));

    public ICollection<SRClientBase> Clients { get; set; }

    public string ServerVersion { get; set; }

    public readonly string Encode()
    {
        return JsonSerializer.Serialize(this, Info) + "\n";
    }
}
