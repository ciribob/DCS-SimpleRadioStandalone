using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using SRS.Protocol.Json;
using SRS.Protocol.Player;

namespace SRS.Protocol;

public class NetworkMessage
{
    public enum MessageType
    {
        UPDATE, //META Data update - No Radio Information
        PING,
        SYNC,
        RADIO_UPDATE, //Only received server side
        SERVER_SETTINGS,
        CLIENT_DISCONNECT, // Client disconnected
        VERSION_MISMATCH,
        EXTERNAL_AWACS_MODE_PASSWORD, // Received server side to "authenticate"/pick side for external AWACS mode
        EXTERNAL_AWACS_MODE_DISCONNECT // Received server side on "voluntary" disconnect by the client (without closing the server connection)
        ,
        GATEWAY_CLIENT_FULL_UPDATE,
        GATEWAY_CLIENT_METADATA_UPDATE,
        GATEWAY_CLIENT_DISCONNECT
    }

    // generated at build time, because reflection doesn't work under NativeAOT (the DCS gateway and lua-srs)
    internal static readonly IJsonTypeInfoResolver WithoutLocalProperties =
        NetworkMessageJsonContext.Default.WithAddedModifier(JsonNetworkPropertiesResolver.StripNetworkIgnored);

    private static readonly JsonSerializerOptions JsonSerializerSettings = new()
    {
        // strip out things not required for the TCP sync
        TypeInfoResolver = WithoutLocalProperties,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        IncludeFields = true,
    };

    /// <summary>Options for reading a NetworkMessage off the wire.</summary>
    private static readonly JsonSerializerOptions DecodeOptions = new()
    {
        TypeInfoResolver = NetworkMessageJsonContext.Default,
        IncludeFields = true,
        Converters = { new FiniteDouble(), new FiniteFloat() }
    };

    private static readonly JsonTypeInfo<NetworkMessage> EncodeInfo =
        (JsonTypeInfo<NetworkMessage>)JsonSerializerSettings.GetTypeInfo(typeof(NetworkMessage));

    private static readonly JsonTypeInfo<NetworkMessage> DecodeInfo =
        (JsonTypeInfo<NetworkMessage>)DecodeOptions.GetTypeInfo(typeof(NetworkMessage));

    public static NetworkMessage Decode(string json) => JsonSerializer.Deserialize(json, DecodeInfo);

    [JsonPropertyName("Client")] public SRClientBase Client { get; set; }

    [JsonPropertyName("MsgType")] public MessageType MsgType { get; set; }

    [JsonPropertyName("Clients")] public List<SRClientBase> Clients { get; set; }

    [JsonPropertyName("ServerSettings")] public Dictionary<string, string> ServerSettings { get; set; }

    [JsonPropertyName("ExternalAWACSModePassword")] public string ExternalAWACSModePassword { get; set; }

    [JsonPropertyName("Version")] public string Version { get; set; }

    public string Encode()
    {
        Version = SRSVersion.Current;
        return JsonSerializer.Serialize(this, EncodeInfo) + "\n";
    }
}
[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(NetworkMessage))]
[JsonSerializable(typeof(ClientListExport))]
internal partial class NetworkMessageJsonContext : JsonSerializerContext
{
}
