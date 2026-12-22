using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;

/// <summary>
///     Speaks on a server for people who are on another voice system. Each of them shows up as a client of their own, but
///     all share one connection, which is made again whenever it is lost.
/// </summary>
/// <remarks>
///     It has no thread of its own: call <see cref="Update" /> at least once a second, and everything else from the same
///     thread. Nothing here waits for the network. After a lost connection the server has forgotten everyone, so
///     <see cref="Set" /> all of them regularly. It only sends what has changed.
/// </remarks>
public sealed class GatewayClient
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan MinBackoff = TimeSpan.FromSeconds(2);

    // others need a moment to receive the radios of a new client before they play its voice
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(1);

    private readonly string _guid = ShortGuid.NewGuid();
    private readonly string _name;
    private readonly Dictionary<string, (SRClientBase Client, long Since)> _registered = new();
    private readonly Func<IPEndPoint> _server;
    private TimeSpan _backoff = MinBackoff;
    private long _nextAttempt = long.MinValue;
    private SendOnlyClient _connection;
    private long _started;

    /// <param name="name">Of the gateway itself.</param>
    /// <param name="server">Asked for every attempt, so that a host name can be looked up again.</param>
    public GatewayClient(string name, Func<IPEndPoint> server)
    {
        _name = name;
        _server = server;
    }

    /// <summary>Gets every voice packet the server sends. Called on the voice thread.</summary>
    public Action<byte[]> VoiceReceived { get; init; }

    /// <summary>Someone joined or changed (true), or left (false). Called on the thread of the connection.</summary>
    public Action<SRClientBase, bool> ClientChanged { get; init; }

    /// <summary>The connection was made or lost: call <see cref="Update" /> soon. Raised on any thread.</summary>
    public event Action UpdateNeeded;

    /// <summary>As of the last <see cref="Update" />.</summary>
    public bool IsConnected { get; private set; }

    /// <summary>The clients on the server that no gateway speaks for.</summary>
    public IEnumerable<SRClientBase> RealClients => _connection == null
        ? []
        // the server doesn't say that our own are gateway clients
        : _connection.Clients.Values.Where(client => !client.Gateway && !client.GatewayClient &&
                                                     client.ClientGuid != _guid &&
                                                     !_registered.ContainsKey(client.ClientGuid));

    /// <summary>Connects, notices a lost connection, and tries again after 2 seconds, then 4, up to a minute.</summary>
    /// <returns>Whether there is a new connection, or it was lost.</returns>
    public bool Update()
    {
        var now = MonotonicClock.Ticks;
        if (_connection == null)
        {
            if (now >= _nextAttempt) Connect(now);
            return false;
        }

        if (_connection.Ended.IsCompleted)
        {
            Lost(IsConnected ? "connection closed" : "connect failed");
            return true;
        }

        if (IsConnected) return false;
        if (_connection.IsConnected)
        {
            Logger.Info($"Connected to SRS at {_connection.Server}");
            _backoff = MinBackoff;
            return IsConnected = true;
        }

        if (now - _started <= ConnectTimeout.Ticks) return false;
        Lost("connect timed out");
        return true;
    }

    /// <summary>Adds a client, or changes it if it is different. Does nothing without a connection.</summary>
    public void Set(SRClientBase client)
    {
        if (!IsConnected) return;

        var since = MonotonicClock.Ticks;
        if (_registered.TryGetValue(client.ClientGuid, out var current))
        {
            var sameDetails = current.Client.MetaDataEquals(client, false);
            if (sameDetails && Equals(current.Client.RadioInfo, client.RadioInfo)) return;
            Logger.Info($"Updating {client.Name}: {(sameDetails ? "radios" : "details")} changed");
            since = current.Since;
        }
        else
        {
            Logger.Info($"Registering {client.Name} (unit {client.RadioInfo?.unitId}, seat {client.Seat})");
        }

        _registered[client.ClientGuid] = (client, since);
        _connection.Register(client);
    }

    /// <returns>Whether it was there.</returns>
    public bool Remove(string guid)
    {
        if (!_registered.Remove(guid, out var current)) return false;
        _connection.Unregister(current.Client);
        return true;
    }

    public bool Contains(string guid)
    {
        return _registered.ContainsKey(guid);
    }

    /// <summary>Whether others have had time to learn about the client. They don't play its voice before.</summary>
    public bool IsSettled(string guid)
    {
        return _registered.TryGetValue(guid, out var current) &&
               MonotonicClock.Ticks - current.Since >= Settle.Ticks;
    }

    /// <summary>Sends 40 ms of the voice of a client.</summary>
    public bool Send(VoiceSender sender, byte[] opus, double[] frequencies, byte[] modulations, byte[] encryptions,
        uint unitId)
    {
        return IsConnected && _registered.ContainsKey(sender.Guid) &&
               _connection.Send(sender, opus, frequencies, modulations, encryptions, unitId);
    }

    /// <summary>Leaves the server, which forgets everyone at once.</summary>
    /// <returns>Done when the connection is closed.</returns>
    public Task StopAsync()
    {
        var connection = _connection;
        Disconnect();
        _nextAttempt = long.MaxValue;
        return connection?.Ended ?? Task.CompletedTask;
    }

    private void Connect(long now)
    {
        _started = now;
        try
        {
            var connection = new SendOnlyClient(new SRClientBase
            {
                ClientGuid = _guid,
                Name = _name,
                Coalition = 0,
                Gateway = true,
                RadioInfo = new PlayerRadioInfoBase(),
                LatLngPosition = new LatLngPosition()
            }, _server(), VoiceReceived);
            Logger.Info($"Connecting to SRS at {connection.Server}");
            if (ClientChanged != null) connection.ClientChanged += ClientChanged;
            connection.Connected.ContinueWith(_ => UpdateNeeded?.Invoke(), TaskScheduler.Default);
            connection.Ended.ContinueWith(_ => UpdateNeeded?.Invoke(), TaskScheduler.Default);
            _connection = connection;
            connection.Connect();
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not start the SRS connection: {ex.Message}");
            Lost("connect failed");
        }
    }

    private void Lost(string reason)
    {
        var wasConnected = IsConnected;
        Disconnect();
        _nextAttempt = MonotonicClock.Ticks + _backoff.Ticks;
        if (wasConnected) Logger.Warn($"Lost SRS connection ({reason}) - reconnecting in {_backoff.TotalSeconds:0} s");
        else Logger.Info($"SRS not reachable ({reason}) - retrying in {_backoff.TotalSeconds:0} s");
        _backoff = TimeSpan.FromTicks(Math.Min(MaxBackoff.Ticks, _backoff.Ticks * 2));
    }

    private void Disconnect()
    {
        _connection?.Leave();
        _connection = null;
        IsConnected = false;
        _registered.Clear(); // the server forgets them with the connection
    }
}