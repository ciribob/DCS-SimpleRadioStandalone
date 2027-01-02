using System.Text.Json.Serialization;

namespace SRS.Protocol.Player;

/// <summary>
///     A client as it is sent over the network. What a server or client keeps track of besides this belongs in a class
///     of its own.
/// </summary>
public class ClientData
{
    private string _name = "";

    [JsonConstructor]
    public ClientData()
    {
    }

    /// <summary>Takes over everything; the radios and the position are shared with the other one.</summary>
    protected ClientData(ClientData other)
    {
        ClientGuid = other.ClientGuid;
        RadioInfo = other.RadioInfo;
        Gateway = other.Gateway;
        GatewayClient = other.GatewayClient;
        CopyMetadataFrom(other);
    }

    [JsonPropertyName("ClientGuid")] public string ClientGuid { get; set; } = null!; // messages without one are refused

    [JsonPropertyName("Name")] public string Name
    {
        get => _name;
        set => _name = string.IsNullOrEmpty(value) ? "---" : value;
    }

    /// <summary>0 for spectators, 1 for red, 2 for blue.</summary>
    [JsonPropertyName("Coalition")] public int Coalition { get; set; }

    [JsonPropertyName("AllowRecord")] public bool AllowRecord { get; set; }

    [JsonPropertyName("Seat")] public int Seat { get; set; }

    [JsonPropertyName("RadioInfo")] public PlayerRadioData? RadioInfo { get; set; }

    [JsonPropertyName("LatLngPosition")] public LatLngPosition? LatLngPosition { get; set; }

    /// <summary>A program that speaks for others over its connection.</summary>
    [JsonPropertyName("Gateway")] public bool Gateway { get; set; }

    [JsonPropertyName("DISEntityId")] public int DISEntityId { get; set; } = -1;

    /// <summary>Somebody a gateway speaks for.</summary>
    [JsonPropertyName("GatewayClient")] public bool GatewayClient { get; set; }

    public override string ToString()
    {
        var side = Coalition switch
        {
            1 => "Red",
            2 => "Blue",
            _ => "Spectator"
        };
        return Name == "" ? "Unknown" : $"{Name} - {side} {LatLngPosition}";
    }

    /// <summary>All but the radios and what never changes.</summary>
    public void CopyMetadataFrom(ClientData other)
    {
        Name = other.Name;
        Coalition = other.Coalition;
        LatLngPosition = other.LatLngPosition;
        Seat = other.Seat;
        AllowRecord = other.AllowRecord;
        DISEntityId = other.DISEntityId;
    }

    public bool MetaDataEquals(ClientData? other, bool usePosition)
    {
        if (other == null) return false;

        return ClientGuid == other.ClientGuid
               && Name == other.Name
               && Coalition == other.Coalition
               && Seat == other.Seat
               && AllowRecord == other.AllowRecord
               && DISEntityId == other.DISEntityId
               && (!usePosition || Equals(LatLngPosition, other.LatLngPosition));
    }

    public ClientData DeepClone()
    {
        return new ClientData(this)
        {
            RadioInfo = RadioInfo?.DeepClone(),
            LatLngPosition = LatLngPosition?.DeepClone()
        };
    }
}
