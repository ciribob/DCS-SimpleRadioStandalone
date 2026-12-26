using System;
using System.Net;
using SRS.Protocol.Player;

namespace SRS.Server.Core;

/// <summary>A client on this server, with what only the server knows. That is never sent to anyone.</summary>
public sealed class ServerClient(ClientData client, Guid session, IPAddress? sessionAddress) : ClientData(client)
{
    /// <summary>The connection it joined with. Empty for those a gateway speaks for.</summary>
    public Guid Session { get; } = session;

    /// <summary>
    ///     The IP of the TCP connection this client belongs to (for a gateway's clients, the gateway's). Voice is only
    ///     accepted from here.
    /// </summary>
    public IPAddress? SessionAddress { get; } = sessionAddress;

    /// <summary>Where its voice comes from and goes to, once it is known.</summary>
    public IPEndPoint? VoipPort { get; set; }

    public bool Muted { get; set; }

    /// <summary>The last frequency it transmitted on, to show in the list of clients.</summary>
    public string? TransmittingFrequency { get; set; }

    public DateTime LastTransmissionReceived { get; set; }

    /// <summary>For its voice packets: each one goes out to many.</summary>
    internal Allowance Voice { get; } = new(ClientLimits.VoiceBurst, ClientLimits.VoicePerSecond);
}
