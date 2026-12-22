using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

public enum SRSDisconnectReason
{
    /// <summary>This program wanted it.</summary>
    Requested,

    /// <summary>There was never a connection: wrong address, no server, or a firewall.</summary>
    NoConnection,

    /// <summary>This client and the server can't talk to each other.</summary>
    IncompatibleServer,

    /// <summary>The server or the network ended it, or the client was idle for too long.</summary>
    Lost
}

/// <param name="ServerVersion">Of an incompatible server, if it is known.</param>
public sealed record SRSDisconnect(SRSDisconnectReason Reason, string ServerVersion = null);

public sealed class SRSConnectionException(SRSDisconnect disconnect) : Exception(disconnect.Reason switch
{
    SRSDisconnectReason.Requested => "Disconnected before the connection was complete",
    SRSDisconnectReason.NoConnection => "Could not connect to the SRS server",
    SRSDisconnectReason.IncompatibleServer => $"The SRS server has another version: {disconnect.ServerVersion}",
    _ => "The SRS server closed the connection"
})
{
    public SRSDisconnect Disconnect { get; } = disconnect;
}