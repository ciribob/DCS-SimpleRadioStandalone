using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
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
    private static readonly LogLimiter Repeated = new(Logger);

    private readonly BanList _bans;
    private readonly ConcurrentDictionary<string, ServerClient> _clients;
    private readonly ServerEvents _events;
    private readonly PortForwarding? _natHandler;
    private readonly ClientRules _rules;
    private readonly ISettingsStore<ServerSettings> _settings;
    private long _waitingCheckedAt;

    public ServerSync(ConcurrentDictionary<string, ServerClient> clients, BanList bans, ServerEvents events,
        ISettingsStore<ServerSettings> settings, ServerPresets presets) : base(IPAddress.Any, settings.Current.Port)
    {
        _clients = clients;
        _bans = bans;
        _events = events;
        _settings = settings;
        _settings.Changed += OnSettingsChanged;
        _rules = new ClientRules(clients, this, settings, presets, events);

        OptionKeepAlive = true;
        if (settings.Current.UpnpEnabled) _natHandler = new PortForwarding(settings.Current.Port);
    }

    IClientConnection? IClientConnections.Find(Guid id)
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
        Repeated.Write(LogLevel.Error, "accept", $"TCP SERVER ERROR: {error} ");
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
            session.Failed(ex);
        }
    }

    public void HandleDisconnect(SRSClientSession session)
    {
        try
        {
            _rules.HandleDisconnect(session);
        }
        catch (Exception ex)
        {
            // on whichever thread closed the connection, where an exception would end the server
            session.Failed(ex);
        }
    }

    /// <summary>Whether another connection from its address may wait to join.</summary>
    public bool HasRoomFor(SRSClientSession newOne)
    {
        if (newOne.IsLocal || newOne.Address is not { } address) return true;

        return Sessions.Values.OfType<SRSClientSession>().Count(session =>
            session != newOne && session.State.ClientGuid == null && address.Equals(session.Address)) < ClientLimits.NotJoined;
    }

    /// <summary>Each client may have some data waiting, but together it could still be more than there is memory.</summary>
    public void LimitWaiting()
    {
        var now = MonotonicClock.Ticks;
        var last = Interlocked.Read(ref _waitingCheckedAt);
        if (now - last < TimeSpan.TicksPerSecond / 10 ||
            Interlocked.CompareExchange(ref _waitingCheckedAt, now, last) != last) return;

        var waiting = Sessions.Values.OfType<SRSClientSession>().Select(session => (session, session.WaitingBytes))
            .Where(w => w.WaitingBytes > 0).OrderByDescending(w => w.WaitingBytes).ToList();
        var all = waiting.Sum(w => w.WaitingBytes);
        foreach (var (session, bytes) in waiting)
        {
            if (all <= ClientLimits.WaitingBytesForAll) return;

            session.DropTooSlow();
            all -= bytes;
        }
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
