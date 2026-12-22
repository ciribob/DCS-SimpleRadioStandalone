using System;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

/// <summary>A connection made or lost. A client that has only just connected has no GUID yet.</summary>
public sealed record ConnectionEvent(bool Connected, string Address, string ClientGuid);

/// <summary>What the parts of a server report to whoever runs it. Raised on network threads.</summary>
internal sealed class ServerEvents
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public event Action Changed;
    public event Action<ConnectionEvent> ConnectionChanged;

    public void RaiseChanged()
    {
        Safely(() => Changed?.Invoke());
    }

    public void RaiseConnection(ConnectionEvent connection)
    {
        Safely(() => ConnectionChanged?.Invoke(connection));
    }

    // a listener's mistake must not cost a client its connection
    private static void Safely(Action raise)
    {
        try
        {
            raise();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error in a server event handler");
        }
    }
}
