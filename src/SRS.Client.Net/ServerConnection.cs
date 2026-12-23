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

/// <summary>One client's connection to a server. Every event is awaited before the next message is read.</summary>
/// <summary>One connection to a server, from connecting until it ends. It can't be used again.</summary>
public class ServerConnection
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly int MAX_DECODE_ERRORS = 5;
    private readonly ConnectedClients _clients;
    private readonly SyncedServerSettings _serverSettings;

    // the server knows this client: before that, only the sync message may be sent
    private volatile bool _joined;
    private long _lastSent = -1;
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

    public async Task RequestExternalAWACSAsync(string name, string password)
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

            client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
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
                        switch (serverMessage.MsgType)
                        {
                            case NetworkMessage.MessageType.PING:
                                // Do nothing for now
                                break;
                            case NetworkMessage.MessageType.RADIO_UPDATE:
                            case NetworkMessage.MessageType.UPDATE:

                                if (serverMessage.ServerSettings != null)
                                    _serverSettings.Decode(serverMessage.ServerSettings!);

                                if (_clients.TryGetValue(serverMessage.Client!.ClientGuid, out var srClient))
                                {
                                    srClient.CopyMetadataFrom(serverMessage.Client);
                                    if (serverMessage.MsgType == NetworkMessage.MessageType.RADIO_UPDATE)
                                        srClient.RadioInfo = serverMessage.Client!.RadioInfo ?? srClient.RadioInfo;
                                }
                                else
                                {
                                    srClient = new RemoteClient(serverMessage.Client);
                                    _clients[srClient.ClientGuid] = srClient;
                                }

                                await RaiseClientAsync(srClient, true);

                                break;
                            case NetworkMessage.MessageType.SYNC:
                                // Logger.Info("Recevied: " + NetworkMessage.MessageType.SYNC);

                                //check server version
                                if (serverMessage.Version == null)
                                {
                                    Logger.Error("Disconnecting Unversioned Server");
                                    await RequestDisconnectAsync();
                                    break;
                                }

                                var serverVersion = Version.Parse(serverMessage.Version!);
                                var protocolVersion = Version.Parse(SRSVersion.MinimumProtocol);

                                _serverSettings.ServerVersion = serverMessage.Version;

                                if (serverVersion < protocolVersion)
                                {
                                    Logger.Error(
                                        $"Server version ({serverMessage.Version}) older than minimum procotol version ({SRSVersion.MinimumProtocol}) - disconnecting");

                                    //TODO show warning
                                    ShowVersionMistmatchWarning(serverMessage.Version!);

                                    await RequestDisconnectAsync();
                                    break;
                                }

                                if (serverMessage.Clients != null)
                                    foreach (var client in serverMessage.Clients.Select(c => new RemoteClient(c)))
                                    {
                                        _clients[client.ClientGuid] = client;

                                        await RaiseClientAsync(client, true);
                                    }

                                //add server settings
                                if (serverMessage.ServerSettings != null)
                                    _serverSettings.Decode(serverMessage.ServerSettings);
                                await RaiseAsync(Synchronised, h => h());
                                break;

                            case NetworkMessage.MessageType.SERVER_SETTINGS:

                                _serverSettings.Decode(serverMessage.ServerSettings!);
                                _serverSettings.ServerVersion = serverMessage.Version;

                                if (!_serverSettings.Current.ExternalAWACSMode)
                                    await RaiseAsync(ExternalAWACSEnded, h => h());

                                break;
                            case NetworkMessage.MessageType.CLIENT_DISCONNECT:

                                if (_clients.TryRemove(serverMessage.Client!.ClientGuid, out var outClient))
                                    await RaiseClientAsync(outClient, false);

                                break;
                            case NetworkMessage.MessageType.VERSION_MISMATCH:
                                Logger.Error(
                                    $"Version Mismatch Between Client ({SRSVersion.Current}) & Server ({serverMessage.Version}) - Disconnecting");

                                //TODO handle this on the client
                                ShowVersionMistmatchWarning(serverMessage.Version!);

                                await RequestDisconnectAsync();
                                break;
                            case NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD:


                                if (serverMessage.Client!.Coalition == 0)
                                {
                                    Logger.Info("External AWACS mode authentication failed");
                                    //TODO handle this on the client
                                    await RaiseAsync(ExternalAWACSEnded, h => h());
                                }
                                else
                                {
                                    //TODO handle this on the client
                                    await RaiseAsync(ExternalAWACSGranted, h => h(serverMessage.Client!.Coalition));
                                }

                                break;
                            default:
                                Logger.Error($"Received unknown {line}");
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        decodeErrors++;
                        Logger.Error(ex, "Client exception reading from socket ");

                        if (decodeErrors > MAX_DECODE_ERRORS)
                        {
                            ShowVersionMistmatchWarning("unknown");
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

    private void ShowVersionMistmatchWarning(string serverVersion)
    {
        _ = RaiseAsync(IncompatibleServer, h => h(serverVersion));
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
            message.Version = SRSVersion.Current;

            var json = message.Encode();

            if (message.MsgType == NetworkMessage.MessageType.RADIO_UPDATE)
                Logger.Debug("Sending Radio Update To Server: " + json);

            var bytes = Encoding.UTF8.GetBytes(json);
            await _stream!.WriteAsync(bytes);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Client exception sending to server");

            await RequestDisconnectAsync();
        }
    }

    public async Task SendPingAsync()
    {
        await SendToServerAsync(new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.PING
        });
    }

    /// <summary>Ends the connection, or stops connecting. StatusChanged tells when that is done.</summary>
    public Task RequestDisconnectAsync()
    {
        return _stop.CancelAsync();
    }
}
