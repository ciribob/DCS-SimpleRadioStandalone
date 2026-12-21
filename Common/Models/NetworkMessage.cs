using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Models;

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

    // Source-generated metadata first (needed under NativeAOT, e.g. the DCS gateway, where reflection-based
    // System.Text.Json cannot create the property accessors), reflection as the fallback elsewhere.
    private static readonly IJsonTypeInfoResolver NetworkResolver =
        JsonTypeInfoResolver.Combine(NetworkMessageJsonContext.Default, new DefaultJsonTypeInfoResolver());

    private static readonly JsonSerializerOptions JsonSerializerSettings = new()
    {
        // strip out things not required for the TCP sync
        TypeInfoResolver = NetworkResolver.WithAddedModifier(JsonNetworkPropertiesResolver.StripNetworkIgnored),
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        IncludeFields = true,
    };

    /// <summary>Options for reading a NetworkMessage off the wire.</summary>
    public static readonly JsonSerializerOptions DecodeOptions = new()
    {
        TypeInfoResolver = NetworkResolver,
        IncludeFields = true,
    };

    public static NetworkMessage Decode(string json) => JsonSerializer.Deserialize<NetworkMessage>(json, DecodeOptions);

    public SRClientBase Client { get; set; }

    public MessageType MsgType { get; set; }

    public List<SRClientBase> Clients { get; set; }

    public Dictionary<string, string> ServerSettings { get; set; }

    public string ExternalAWACSModePassword { get; set; }

    public string Version { get; set; }

    public string Encode()
    {
        Version = UpdaterChecker.VERSION;
        return JsonSerializer.Serialize(this, JsonSerializerSettings) + "\n";
    }
}
[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(NetworkMessage))]
internal partial class NetworkMessageJsonContext : JsonSerializerContext
{
}
