using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ciribob.DCS.SimpleRadio.Standalone.Gateway;

/// <summary>srs-gateway.json, read from the gateway's own folder.</summary>
public sealed class GatewayConfig
{
    /// <summary>SRS server address.</summary>
    public string SRSHost { get; set; } = "127.0.0.1";

    /// <summary>SRS server port (TCP sync and UDP voice).</summary>
    public int SRSPort { get; set; } = 5002;

    /// <summary>Name of the gateway's own SRS connection.</summary>
    public string GatewayName { get; set; } = "DCS Voice Gateway";

    /// <summary>Prefix added to each DCS player's name in the SRS client list.</summary>
    public string DummyNamePrefix { get; set; } = "[DCS] ";

    /// <summary>
    /// DCS's network radio state reports frequencies with up to ~2 kHz of offset
    /// (e.g. 116.0019 MHz for 116.000), while SRS matches within 500 Hz, so frequencies are
    /// rounded to this step. 5 kHz also maps 8.33 kHz channels onto their channel names
    /// (118.00833 MHz -> 118.010), which is what SRS users tune.
    /// </summary>
    public int FrequencyRoundingHz { get; set; } = 5000;

    /// <summary>
    /// When true (normal use), a DCS player's dummy is withdrawn, and their DCS voice not relayed,
    /// while a real SRS client is in the same unit and seat, so nobody is heard twice.
    /// Set false for testing, to hear the gateway's relay on an SRS client that is itself
    /// connected to your DCS aircraft.
    /// </summary>
    public bool WithdrawForRealSRSClients { get; set; } = true;

    public static GatewayConfig Load(string path)
    {
        if (!File.Exists(path))
        {
            var created = new GatewayConfig();
            File.WriteAllText(path, JsonSerializer.Serialize(created, GatewayConfigJson.Default.GatewayConfig));
            return created;
        }

        return JsonSerializer.Deserialize(File.ReadAllText(path), GatewayConfigJson.Default.GatewayConfig)
               ?? throw new InvalidDataException($"Could not read {path}");
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(GatewayConfig))]
internal partial class GatewayConfigJson : JsonSerializerContext
{
}
