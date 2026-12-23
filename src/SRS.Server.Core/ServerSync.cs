using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using NLog;
using SRS.Protocol;
using SRS.Server.Core.NetCoreServer;
using SRS.Settings;

namespace SRS.Server.Core;

/// <summary>The TCP connections of the server. What the messages do is up to <see cref="ClientRules" />.</summary>
internal sealed class ServerSync : TcpServer, IClientConnections
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private readonly BanList _bans;
    private readonly ConcurrentDictionary<string, ServerClient> _clients;
    private readonly ServerEvents _events;
    private readonly PortForwarding _natHandler;
    private readonly ClientRules _rules;
    private readonly ServerSettingsStore _settings;

    public ServerSync(ConcurrentDictionary<string, ServerClient> clients, BanList bans, ServerEvents events,
        ServerSettingsStore settings) : base(IPAddress.Any, settings.Current.Port)
    {
        _clients = clients;
        _bans = bans;
        _events = events;
        _settings = settings;
        _settings.Changed += OnSettingsChanged;
        _rules = new ClientRules(clients, this, settings, events);

        OptionKeepAlive = true;
        if (settings.Current.UpnpEnabled) _natHandler = new PortForwarding(settings.Current.Port);
    }

    IClientConnection IClientConnections.Find(Guid id)
    {
        return FindSession(id) as IClientConnection;
    }

    public void SendToAll(string message, Guid? except = null)
    {
        if (except is { } id) MulticastAllExeceptOne(message, id);
        else Multicast(message);
    }

    private void OnSettingsChanged(ServerSettings old, ServerSettings settings)
    {
        Task.Run(() =>
        {
            try
            {
                _rules.SendSettings();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Exception Sending Server Settings ");
            }
        });
    }

    protected override TcpSession CreateSession()
    {
        return new SRSClientSession(this, _bans, _events);
    }

    protected override void OnError(SocketError error)
    {
        Logger.Error($"TCP SERVER ERROR: {error} ");
    }

    /// <summary>Starts accepting clients. Throws if the port can't be used.</summary>
    public void Listen()
    {
        Start();
        _natHandler?.Open();
    }

    public void HandleMessage(SRSClientSession session, NetworkMessage message)
    {
        try
        {
            _rules.Handle(session, message);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Exception Handling Message " + ex.Message);
        }
    }

    public void HandleDisconnect(SRSClientSession session)
    {
        _rules.HandleDisconnect(session);
    }

    public void RequestStop()
    {
        _settings.Changed -= OnSettingsChanged;

        _natHandler?.Close();

        try
        {
            DisconnectAll();
            if (IsStarted) Stop();
            _clients.Clear();
        }
        catch (Exception)
        {
            // it is going away anyway
        }
    }
}
