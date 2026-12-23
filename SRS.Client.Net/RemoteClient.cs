using SRS.Protocol.Player;

namespace SRS.Client.Net;

/// <summary>Somebody on the server we are on, with what only this program knows about them.</summary>
public sealed class RemoteClient : SRClientBase
{
    private float _lineOfSightLoss;

    public RemoteClient()
    {
    }

    public RemoteClient(SRClientBase client) : base(client)
    {
    }

    /// <summary>We don't want to hear them.</summary>
    public bool Muted { get; set; }

    /// <summary>
    ///     0 is a full line of sight, 1 none. It starts at 0, so that everyone is heard when no game works it out.
    /// </summary>
    public float LineOfSightLoss
    {
        get => LatLngPosition is { lat: 0, lng: 0 } ? 0 : _lineOfSightLoss;
        set => _lineOfSightLoss = value;
    }
}
