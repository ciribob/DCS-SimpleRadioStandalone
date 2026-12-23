using System.Text.Json.Serialization;

namespace SRS.Protocol.Player;

/// <summary>
///     A client as it is sent over the network. What a server or client keeps track of besides this belongs in a class
///     of its own.
/// </summary>
public class SRClientBase
{
    private string _name = "";

    [JsonConstructor]
    public SRClientBase()
    {
    }

    /// <summary>Takes over everything; the radios and the position are shared with the other one.</summary>
    protected SRClientBase(SRClientBase other)
    {
        ClientGuid = other.ClientGuid;
        RadioInfo = other.RadioInfo;
        Gateway = other.Gateway;
        GatewayClient = other.GatewayClient;
        CopyMetadataFrom(other);
    }

    public string ClientGuid { get; set; }

    public string Name
    {
        get => _name;
        set => _name = string.IsNullOrEmpty(value) ? "---" : value;
    }

    /// <summary>0 for spectators, 1 for red, 2 for blue.</summary>
    public int Coalition { get; set; }

    public bool AllowRecord { get; set; }

    public int Seat { get; set; }

    public PlayerRadioInfoBase RadioInfo { get; set; }

    public LatLngPosition LatLngPosition { get; set; }

    /// <summary>A program that speaks for others over its connection.</summary>
    public bool Gateway { get; set; }

    public int DISEntityId { get; set; } = -1;

    /// <summary>Somebody a gateway speaks for.</summary>
    public bool GatewayClient { get; set; }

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
    public void CopyMetadataFrom(SRClientBase other)
    {
        Name = other.Name;
        Coalition = other.Coalition;
        LatLngPosition = other.LatLngPosition;
        Seat = other.Seat;
        AllowRecord = other.AllowRecord;
        DISEntityId = other.DISEntityId;
    }

    public bool MetaDataEquals(SRClientBase other, bool usePosition)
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

    public SRClientBase DeepClone()
    {
        return new SRClientBase(this)
        {
            RadioInfo = RadioInfo?.DeepClone(),
            LatLngPosition = LatLngPosition?.DeepClone()
        };
    }
}
