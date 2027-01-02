using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Client.Net;

/// <summary>
///     One connection to a server, from connecting until it ends. It can't be used again. Every event is awaited before
///     the next message is read.
/// </summary>
public class ServerConnection
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly int MAX_DECODE_ERRORS = 5;
    private readonly ConnectedClients _clients;
    private readonly SyncedServerSettings _serverSettings;

    // the server knows this client: before that, only the sync message may be sent
    private volatile bool _joined;
    private long _lastSent = -1;

    // one message at a time: on Linux, two that are sent at once can get mixed up
    private readonly SemaphoreSlim _sending = new(1, 1);
    private ClientData _playerUnitState;
    private readonly CancellationTokenSource _stop = new();
    private NetworkStream? _stream;
    private int _started;

    /// <param name="clients">Kept up to date with the other clients.</param>
    /// <param name="serverSettings">Kept up to date with the server's settings.</param>
    public ServerConnection(ClientData playerUnitState, ConnectedClients clients, SyncedServerSettings serverSettings)
    {
        _clients = clients;
        _serverSettings = serverSettings;
        _clients.Clear();
        _playerUnitState = playerUnitState;
    }

    /// <summary>Leave after sending nothing for this many seconds. Null, the default, is never.</summary>
    public Func<int>? IdleTimeoutSeconds { get; init; }

    public event Func<ConnectionStatus, Task>? StatusChanged;

    /// <summary>The server has let this client in and sent its settings and clients.</summary>
    public event Func<Task>? Synchronised;

    /// <summary>A client joined or changed (true), or left (false).</summary>
    public event Func<ClientData, bool, Task>? ClientChanged;

    /// <summary>The server accepted the External AWACS password, for this side.</summary>
    public event Func<int, Task>? ExternalAWACSGranted;

    public event Func<Task>? ExternalAWACSEnded;

    /// <summary>The server's version, which this client can't talk to.</summary>
    public event Func<string, Task>? IncompatibleServer;

    public async Task RequestExternalAWACSAsync(string name, string? password)
    {
        _playerUnitState.Name = name;
        var message = new NetworkMessage
        {
            Client = _playerUnitState,
            ExternalAWACSModePassword = password,
            MsgType = NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD
        };

        await SendToServerAsync(message);
    }

    /// <summary>The server takes the side away, and the name until the next update.</summary>
    public async Task EndExternalAWACSAsync()
    {
        var client = _playerUnitState.DeepClone();
        client.Coalition = 0;
        await SendToServerAsync(new NetworkMessage
        {
            Client = client,
            MsgType = NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_DISCONNECT
        });
    }

    public async Task RemoveGatewayClientAsync(ClientData client)
    {
        var clone = client.DeepClone();
        clone.GatewayClient = true;

        clone.RadioInfo = null;
        var updateMessage = new NetworkMessage
        {
            Client = clone,
            MsgType = NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT
        };

        await SendToServerAsync(updateMessage);
    }

    /// <param name="full">Whether to send the radios too.</param>
    public async Task UpdateGatewayClientAsync(ClientData client, bool full)
    {
        var clone = client.DeepClone();
        clone.GatewayClient = true;
        if (!full) clone.RadioInfo = null;
        if (!NeedsPosition) clone.LatLngPosition = new LatLngPosition();

        await SendToServerAsync(new NetworkMessage
        {
            Client = clone,
            MsgType = full
                ? NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE
                : NetworkMessage.MessageType.GATEWAY_CLIENT_METADATA_UPDATE
        });
    }

    private bool NeedsPosition =>
        _serverSettings.Current.DistanceLimitEnabled || _serverSettings.Current.LineOfSightEnabled;

    /// <summary>Sends a change of this client.</summary>
    /// <param name="full">Whether to send the radios too. If not, nothing is sent unless something changed.</param>
    public async Task UpdateAsync(ClientData client, bool full)
    {
        client = client.DeepClone();
        if (full) await SendRadiosAsync(client);
        else await SendMetadataAsync(client);
    }

    private async Task CheckIfIdleTimeOutAsync()
    {
        if (IdleTimeoutSeconds == null) return;

        var timeout = IdleTimeoutSeconds();
        if (_lastSent > 1 && TimeSpan.FromTicks(MonotonicClock.Ticks - _lastSent).TotalSeconds > timeout)
        {
            Logger.Warn("Disconnecting - Idle Time out");
            await RequestDisconnectAsync();
        }
    }

    /// <summary>Returns at once. StatusChanged tells whether it worked, and when it ended.</summary>
    public void TryConnect(IPEndPoint endpoint)
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
            throw new InvalidOperationException("A connection can only be used once");

        Logger.Info($"TryConnect @ {endpoint}");
        _ = Task.Run(() => RunAsync(endpoint));
    }

    private async Task RunAsync(IPEndPoint server)
    {
        try
        {
            using var client = new TcpClient { SendTimeout = 90000, NoDelay = true };
            // no server there, or its port isn't open
            using (var attempt = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
            {
                attempt.CancelAfter(TimeSpan.FromSeconds(10));
                await client.ConnectAsync(server, attempt.Token);
            }

            if (!TcpKeepAlive.TryEnable(client.Client)) Logger.Warn("Unable to set TCP keepalive times");
            _stream = client.GetStream();
            _lastSent = MonotonicClock.Ticks;

            using var idleCheck = new PeriodicTimer(TimeSpan.FromSeconds(30));
            _ = LeaveWhenIdleAsync(idleCheck);
            await ClientSyncLoopAsync(server);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.Info("Stopped connecting");
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Could not connect to server");
        }

        _joined = false;
        Logger.Info("Disconnected.");
        try
        {
            await RaiseStatusAsync(new ConnectionStatus(false));
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error after disconnecting");
        }
    }

    /// <summary>Ends when the timer is disposed.</summary>
    private async Task LeaveWhenIdleAsync(PeriodicTimer timer)
    {
        while (await timer.WaitForNextTickAsync()) await CheckIfIdleTimeOutAsync();
    }

    private async Task SendRadiosAsync(ClientData client)
    {
        if (!_joined) return;

        if (!NeedsPosition) client.LatLngPosition = new LatLngPosition();
        _playerUnitState = client;
        await SendToServerAsync(new NetworkMessage
            { Client = client, MsgType = NetworkMessage.MessageType.RADIO_UPDATE });
    }

    private async Task SendMetadataAsync(ClientData client)
    {
        if (!_joined) return;

        var needsPosition = NeedsPosition;
        if (_playerUnitState.MetaDataEquals(client, needsPosition)
            && TimeSpan.FromTicks(MonotonicClock.Ticks - _lastSent).TotalSeconds <=
            Constants.CLIENT_UPDATE_INTERVAL_LIMIT)
            return;

        _playerUnitState.AllowRecord = client.AllowRecord;
        _playerUnitState.Coalition = client.Coalition;
        _playerUnitState.Name = client.Name;
        _playerUnitState.Seat = client.Seat;
        _playerUnitState.LatLngPosition = client.LatLngPosition;

        client.RadioInfo = null;
        if (!needsPosition) client.LatLngPosition = new LatLngPosition();
        await SendToServerAsync(new NetworkMessage { Client = client, MsgType = NetworkMessage.MessageType.UPDATE });
    }

    private async Task ClientSyncLoopAsync(IPEndPoint server)
    {
        //clear the clients list
        _clients.Clear();
        _serverSettings.Reset();
        var decodeErrors = 0; //if the JSON is unreadable - new version likely

        using (var reader = new StreamReader(_stream!, Encoding.UTF8))
        {
            try
            {
                //start the loop off by sending a SYNC Request
                await SendToServerAsync(new NetworkMessage
                {
                    Client = _playerUnitState,
                    MsgType = NetworkMessage.MessageType.SYNC
                });
                _joined = true;

                await RaiseStatusAsync(new ConnectionStatus(true, server));

                string? line;
                while ((line = await reader.ReadLineAsync(_stop.Token)) != null)
                    try
                    {
                        // a message without what it needs is an error, like one that can't be read
                        var serverMessage = NetworkMessage.Decode(line)!;
                        decodeErrors = 0; //reset counter
                        Logger.Debug("Received " + serverMessage.MsgType);
                        await HandleAsync(serverMessage);
                    }
                    catch (Exception ex)
                    {
                        decodeErrors++;
                        Logger.Error(ex, "Client exception reading from socket ");

                        if (decodeErrors > MAX_DECODE_ERRORS)
                        {
                            _ = RaiseAsync(IncompatibleServer, h => h("unknown"));
                            await RequestDisconnectAsync();
                            break;
                        }
                    }
            }
            catch (OperationCanceledException)
            {
                Logger.Info("Disconnecting.");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Client exception reading - Disconnecting ");
            }
        }

        //clear the clients list
        _clients.Clear();
    }

    private async Task HandleAsync(NetworkMessage message)
    {
        switch (message.MsgType)
        {
            case NetworkMessage.MessageType.PING:
                break;
            case NetworkMessage.MessageType.RADIO_UPDATE:
            case NetworkMessage.MessageType.UPDATE:
                if (message.ServerSettings != null) _serverSettings.Decode(message.ServerSettings);
                if (HasValidId(message.Client!)) await RaiseClientAsync(Update(message), true);
                break;
            case NetworkMessage.MessageType.SYNC:
                await SynchroniseAsync(message);
                break;
            case NetworkMessage.MessageType.SERVER_SETTINGS:
                _serverSettings.Decode(message.ServerSettings!);
                _serverSettings.ServerVersion = message.Version;
                if (!_serverSettings.Current.ExternalAWACSMode) await RaiseAsync(ExternalAWACSEnded, h => h());
                break;
            case NetworkMessage.MessageType.CLIENT_DISCONNECT:
                if (_clients.TryRemove(message.Client!.ClientGuid, out var gone)) await RaiseClientAsync(gone, false);
                break;
            case NetworkMessage.MessageType.VERSION_MISMATCH:
                await RefuseServerAsync(message.Version);
                break;
            case NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD:
                var side = message.Client!.Coalition;
                if (side == 0)
                {
                    Logger.Info("External AWACS mode authentication failed");
                    await RaiseAsync(ExternalAWACSEnded, h => h());
                }
                else
                {
                    await RaiseAsync(ExternalAWACSGranted, h => h(side));
                }

                break;
            default:
                Logger.Error($"Received unknown message type {message.MsgType}");
                break;
        }
    }

    /// <summary>A client without one is ignored.</summary>
    private static bool HasValidId(ClientData client)
    {
        if (ShortGuid.TryDecode(client.ClientGuid, out _)) return true;

        Logger.Warn($"Ignoring a client with an invalid id: {client.ClientGuid}");
        return false;
    }

    /// <summary>What the server says about one client, who may be new.</summary>
    private RemoteClient Update(NetworkMessage message)
    {
        if (_clients.TryGetValue(message.Client!.ClientGuid, out var client))
        {
            client.CopyMetadataFrom(message.Client);
            if (message.MsgType == NetworkMessage.MessageType.RADIO_UPDATE)
                client.RadioInfo = message.Client.RadioInfo ?? client.RadioInfo;
            return client;
        }

        return _clients[message.Client.ClientGuid] = new RemoteClient(message.Client);
    }

    /// <summary>The answer to our first message: everybody on the server, and its settings.</summary>
    private async Task SynchroniseAsync(NetworkMessage message)
    {
        _serverSettings.ServerVersion = message.Version;
        if (!Version.TryParse(message.Version, out var version) || version < Version.Parse(SRSVersion.MinimumProtocol))
        {
            await RefuseServerAsync(message.Version);
            return;
        }

        try
        {
            foreach (var client in message.Clients ?? [])
            {
                // only this one: the others and the server settings still count
                if (!HasValidId(client)) continue;

                var known = _clients[client.ClientGuid] = new RemoteClient(client);
                await RaiseClientAsync(known, true);
            }

            if (message.ServerSettings != null) _serverSettings.Decode(message.ServerSettings);
        }
        finally
        {
            // the links to games wait for this. Something odd in the answer must not keep them from starting
            await RaiseAsync(Synchronised, h => h());
        }
    }

    private async Task RefuseServerAsync(string? serverVersion)
    {
        Logger.Error($"Server version {serverVersion ?? "unknown"} doesn't work with this client " +
                     $"({SRSVersion.Protocol}, which needs {SRSVersion.MinimumProtocol}) - disconnecting");
        _ = RaiseAsync(IncompatibleServer, h => h(serverVersion ?? "unknown"));
        await RequestDisconnectAsync();
    }

    private Task RaiseStatusAsync(ConnectionStatus status)
    {
        return RaiseAsync(StatusChanged, h => h(status));
    }

    private Task RaiseClientAsync(ClientData client, bool connected)
    {
        return RaiseAsync(ClientChanged, h => h(client, connected));
    }

    private static async Task RaiseAsync<T>(T? handlers, Func<T, Task> call) where T : Delegate
    {
        foreach (var handler in Delegate.EnumerateInvocationList(handlers)) await call(handler);
    }

    private async Task SendToServerAsync(NetworkMessage message)
    {
        if (!_joined && message.MsgType != NetworkMessage.MessageType.SYNC) return;

        try
        {
            _lastSent = MonotonicClock.Ticks;
            message.Version = SRSVersion.Protocol;

            var json = message.Encode();

            if (message.MsgType == NetworkMessage.MessageType.RADIO_UPDATE)
                Logger.Debug("Sending Radio Update To Server: " + json);

            var bytes = Encoding.UTF8.GetBytes(json);
            await _sending.WaitAsync();
            try
            {
                await _stream!.WriteAsync(bytes);
            }
            finally
            {
                _sending.Release();
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Client exception sending to server");

            await RequestDisconnectAsync();
        }
    }

    /// <summary>Ends the connection, or stops connecting. StatusChanged tells when that is done.</summary>
    public Task RequestDisconnectAsync()
    {
        return _stop.CancelAsync();
    }
}
