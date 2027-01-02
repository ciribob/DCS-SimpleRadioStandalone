using SRS.Protocol.Player;

namespace SRS.Client.Net;

/// <summary>Somebody on the server we are on, with what only this program knows about them.</summary>
public sealed class RemoteClient : ClientData
{
    public RemoteClient()
    {
    }

    public RemoteClient(ClientData client) : base(client)
    {
    }

    /// <summary>We don't want to hear them.</summary>
    public bool Muted { get; set; }

    /// <summary>
    ///     Whether they can be seen, from a program that can only say yes or no. Null until it does: then they are heard.
    /// </summary>
    public bool? IsVisible { get; set; }

    /// <summary>What the game says about the ground between us. Null while it doesn't.</summary>
    public TerrainLineOfSight? Terrain { get; set; }
}
