using System;
using System.Collections.Concurrent;
using System.Net;
using SRS.Protocol.Player;

namespace SRS.Server.Core;

/// <summary>One connection to the server, as <see cref="ClientRules" /> see it.</summary>
internal interface IClientConnection
{
    Guid Id { get; }
    /// <summary>Null until it is connected.</summary>
    IPAddress? Address { get; }

    /// <summary>False as soon as it starts to close, before the rules hear of it.</summary>
    bool IsOpen { get; }

    /// <summary>It comes from the server's own computer.</summary>
    bool IsLocal { get; }

    ConnectionState State { get; }
    void Send(string message);

    /// <summary>For the last thing it is told.</summary>
    void SendAndDisconnect(string message);

    void Disconnect();
}

/// <summary>All connections to the server.</summary>
internal interface IClientConnections
{
    /// <summary>Null if it has gone.</summary>
    IClientConnection? Find(Guid id);

    void SendToAll(string message, Guid? except = null);
}

/// <summary>What the server remembers about one connection.</summary>
internal sealed class ConnectionState
{
    /// <summary>The client it joined as. It can't speak for any other, except for those in <see cref="GatewayClients" />.</summary>
    public string? ClientGuid { get; set; }

    /// <summary>Set when it tried to join with a GUID that another connection still holds.</summary>
    public ClientData? PendingClient { get; set; }

    /// <summary>The clients that this connection created as a gateway. Only it may update or remove them.</summary>
    public ConcurrentDictionary<string, bool> GatewayClients { get; } = new();

    /// <summary>The side its password gave it, 0 for a wrong one. Null without External AWACS mode.</summary>
    public int? ExternalAWACSCoalition { get; set; }

    /// <summary>For the list of all clients.</summary>
    public Allowance Lists { get; } = new(ClientLimits.AnswerBurst, ClientLimits.AnswersPerSecond);

    /// <summary>When everyone was last told about this client, with or without its radios.</summary>
    public long MetadataSentAt { get; set; }

    public long RadiosSentAt { get; set; }
}
