using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;

public struct CombinedRadioState
{
    private static readonly IJsonTypeInfoResolver CombinedRadioResolver =
       JsonTypeInfoResolver.Combine(CombinedRadioStateJsonContext.Default, new DefaultJsonTypeInfoResolver());

    private static readonly JsonSerializerOptions JsonSerializerSettings = new()
    {
        // strip out things not required for the TCP sync
        TypeInfoResolver = CombinedRadioResolver.WithAddedModifier(JsonDCSPropertiesResolver.StripDCSIgnored),
        IncludeFields = true,
    };

    public DCSPlayerRadioInfo RadioInfo;

    public int ClientCountConnected;

    public int[] TunedClients;

    public Dictionary<Guid, string> TransmitterNames;

    public string Encode()
    {
        return JsonSerializer.Serialize(this, JsonSerializerSettings) + "\n";
    }
}

[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(CombinedRadioState))]
internal partial class CombinedRadioStateJsonContext : JsonSerializerContext
{
}