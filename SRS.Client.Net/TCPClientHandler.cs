using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;

/// <summary>One client's connection to a server. Every event is awaited before the next message is read.</summary>
public class TCPClientHandler
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly int MAX_DECODE_ERRORS = 5;
    private readonly ConnectedClients _clients;
    private readonly SyncedServerSettings _serverSettings;

    // the server knows this client: before that, only the sync message may be sent
    private volatile bool _joined;
    private long _lastSent = -1;
    private SRClientBase _playerUnitState;
    private IPEndPoint _serverEndpoint;
    private TcpClient _tcpClient;
    private CancellationTokenSource _cts;

    /// <param name="clients">Kept up to date with the other clients.</param>
    /// <param name="serverSettings">Kept up to date with the server's settings.</param>
    public TCPClientHandler(SRClientBase playerUnitState, ConnectedClients clients, SyncedServerSettings serverSettings)
    {
        _clients = clients;
        _serverSettings = serverSettings;
        _clients.Clear();
        _playerUnitState = playerUnitState;
    }

    /// <summary>Leave after sending nothing for this many seconds. Null, the default, is never.</summary>
    public Func<int> IdleTimeoutSeconds { get; init; }

    public event Func<TCPClientStatusMessage, Task> StatusChanged;

    /// <summary>The server has let this client in and sent its settings and clients.</summary>
    public event Func<Task> Synchronised;

    /// <summary>A client joined or changed (true), or left (false).</summary>
    public event Func<SRClientBase, bool, Task> ClientChanged;

    /// <summary>The server accepted the External AWACS password, for this side.</summary>
    public event Func<int, Task> ExternalAwacsGranted;

    public event Func<Task> ExternalAwacsEnded;

    /// <summary>The server's version, which this client can't talk to.</summary>
    public event Func<string, Task> IncompatibleServer;

    public async Task RequestExternalAwacsAsync(string name, string password)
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

    public async Task RemoveGatewayClientAsync(SRClientBase client)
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
    public async Task UpdateGatewayClientAsync(SRClientBase client, bool full)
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
    public async Task UpdateAsync(SRClientBase client, bool full)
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

    [MethodImpl(MethodImplOptions.Synchronized)]
    public void TryConnect(IPEndPoint endpoint)
    {
        _serverEndpoint = endpoint;

        //make absolutely sure we only connect once
        try
        {
            _tcpClient?.Close();
        }
        catch (Exception)
        {
        }

        Logger.Info($"TryConnect @ {_serverEndpoint}");
        // here, so that a disconnect right after this isn't lost
        var cts = _cts = new CancellationTokenSource();
        var tcpThread = new Thread(() => Connect(cts));
        tcpThread.Start();
    }

    private async void Connect(CancellationTokenSource cts)
    {
        _lastSent = MonotonicClock.Ticks;
        using (cts)
        {
            var token = cts.Token;
            using (_tcpClient = new TcpClient())
            {
                try
                {
                    _tcpClient.SendTimeout = 90000;
                    _tcpClient.NoDelay = true;
                    using (var connectioncts = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                    {
                        using (var linkedcts =
                               CancellationTokenSource.CreateLinkedTokenSource([token, connectioncts.Token]))
                        {
                            // Wait for 10 seconds before aborting connection attempt - no SRS server running/port opened in that case
                            // Also abort if the user decides to cancel.
                            await _tcpClient.ConnectAsync(_serverEndpoint.Address, _serverEndpoint.Port,
                                linkedcts.Token);
                        }
                    }


                    if (_tcpClient.Connected)
                    {
                        _tcpClient.NoDelay = true;

                        _tcpClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);

                        using (var idleTimeout = new PeriodicTimer(TimeSpan.FromSeconds(30)))
                        {
                            _ = Task.Run(async Task () =>
                            {
                                Logger.Info("Idle timeout check - Starting.");
                                while (await idleTimeout.WaitForNextTickAsync(token))
                                {
                                    await CheckIfIdleTimeOutAsync();
                                }

                                Logger.Info("Idle timeout check - Stopping.");
                            }, token);

                            await ClientSyncLoopAsync();
                            // On Disposing the periodic timer, it will cancel the associated task.
                        }
                    }
                    else
                    {
                        Logger.Error($"Failed to connect to server @ {_serverEndpoint}");
                        await RaiseStatusAsync(new TCPClientStatusMessage(false,
                            TCPClientStatusMessage.ErrorCode.TIMEOUT));
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Could not connect to server");
                    await RequestDisconnectAsync();
                }

                Disconnect();
            }

            Interlocked.CompareExchange(ref _cts, null, cts);
        }
    }

    private async Task SendRadiosAsync(SRClientBase client)
    {
        if (!_joined) return;

        if (!NeedsPosition) client.LatLngPosition = new LatLngPosition();
        _playerUnitState = client;
        await SendToServerAsync(new NetworkMessage
            { Client = client, MsgType = NetworkMessage.MessageType.RADIO_UPDATE });
    }

    private async Task SendMetadataAsync(SRClientBase client)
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

    private async Task ClientSyncLoopAsync()
    {
        //clear the clients list
        _clients.Clear();
        var decodeErrors = 0; //if the JSON is unreadable - new version likely

        using (var reader = new StreamReader(_tcpClient.GetStream(), Encoding.UTF8))
        {
            try
            {
                //TODO switch to proxy for everything
                //TODO remove _clientstate and just pass in the initial state
                //then use broadcasts / events for the rest

                //start the loop off by sending a SYNC Request
                await SendToServerAsync(new NetworkMessage
                {
                    Client = _playerUnitState,
                    MsgType = NetworkMessage.MessageType.SYNC
                });
                _joined = true;

                await RaiseStatusAsync(new TCPClientStatusMessage(true, _serverEndpoint));

                string line;
                while ((line = await reader.ReadLineAsync(_cts.Token)) != null)
                    try
                    {
                        var serverMessage = NetworkMessage.Decode(line);
                        decodeErrors = 0; //reset counter
                        if (serverMessage != null)
                            Logger.Debug("Received " + serverMessage.MsgType);
                        switch (serverMessage.MsgType)
                        {
                            case NetworkMessage.MessageType.PING:
                                // Do nothing for now
                                break;
                            case NetworkMessage.MessageType.RADIO_UPDATE:
                            case NetworkMessage.MessageType.UPDATE:

                                if (serverMessage.ServerSettings != null)
                                    _serverSettings.Decode(serverMessage.ServerSettings);

                                SRClientBase srClient;
                                if (_clients.TryGetValue(serverMessage.Client.ClientGuid, out srClient))
                                {
                                    if (serverMessage.MsgType == NetworkMessage.MessageType.RADIO_UPDATE)
                                        HandleFullUpdate(serverMessage, srClient);
                                    else if (serverMessage.MsgType == NetworkMessage.MessageType.UPDATE)
                                        HandlePartialUpdate(serverMessage, srClient);
                                }
                                else
                                {
                                    var connectedClient = serverMessage.Client;

                                    //init with LOS true so you can hear them incase of bad DCS install where
                                    //LOS isnt working
                                    connectedClient.LineOfSightLoss = 0.0f;
                                    //0.0 is NO LOSS therefore full Line of sight

                                    _clients[serverMessage.Client.ClientGuid] = connectedClient;

                                    srClient = connectedClient;

                                    // Logger.Debug("Received New Client: " + NetworkMessage.MessageType.UPDATE +
                                    //             " From: " +
                                    //             serverMessage.Client.Name + " Coalition: " +
                                    //             serverMessage.Client.Coalition);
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

                                var serverVersion = Version.Parse(serverMessage.Version);
                                var protocolVersion = Version.Parse(SRSVersion.MinimumProtocol);

                                _serverSettings.ServerVersion = serverMessage.Version;

                                if (serverVersion < protocolVersion)
                                {
                                    Logger.Error(
                                        $"Server version ({serverMessage.Version}) older than minimum procotol version ({SRSVersion.MinimumProtocol}) - disconnecting");

                                    //TODO show warning
                                    ShowVersionMistmatchWarning(serverMessage.Version);

                                    await RequestDisconnectAsync();
                                    break;
                                }

                                if (serverMessage.Clients != null)
                                    foreach (var client in serverMessage.Clients)
                                    {
                                        //init with LOS true so you can hear them incase of bad DCS install where
                                        //LOS isnt working
                                        client.LineOfSightLoss = 0.0f;
                                        //0.0 is NO LOSS therefore full Line of sight
                                        _clients[client.ClientGuid] = client;

                                        await RaiseClientAsync(client, true);
                                    }

                                //add server settings
                                _serverSettings.Decode(serverMessage.ServerSettings);
                                await RaiseAsync(Synchronised, h => h());
                                break;

                            case NetworkMessage.MessageType.SERVER_SETTINGS:

                                _serverSettings.Decode(serverMessage.ServerSettings);
                                _serverSettings.ServerVersion = serverMessage.Version;

                                if (!_serverSettings.Current.ExternalAwacsMode)
                                    await RaiseAsync(ExternalAwacsEnded, h => h());

                                break;
                            case NetworkMessage.MessageType.CLIENT_DISCONNECT:

                                SRClientBase outClient;
                                _clients.TryRemove(serverMessage.Client.ClientGuid, out outClient);

                                if (outClient != null)
                                    await RaiseClientAsync(outClient, false);

                                break;
                            case NetworkMessage.MessageType.VERSION_MISMATCH:
                                Logger.Error(
                                    $"Version Mismatch Between Client ({SRSVersion.Current}) & Server ({serverMessage.Version}) - Disconnecting");

                                //TODO handle this on the client
                                ShowVersionMistmatchWarning(serverMessage.Version);

                                await RequestDisconnectAsync();
                                break;
                            case NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD:


                                if (serverMessage.Client.Coalition == 0)
                                {
                                    Logger.Info("External AWACS mode authentication failed");
                                    //TODO handle this on the client
                                    await RaiseAsync(ExternalAwacsEnded, h => h());
                                }
                                else
                                {
                                    //TODO handle this on the client
                                    await RaiseAsync(ExternalAwacsGranted, h => h(serverMessage.Client.Coalition));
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

                // do something with line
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

    private void HandlePartialUpdate(NetworkMessage networkMessage, SRClientBase client)
    {
        var updatedSrClient = networkMessage.Client;

        client.AllowRecord = updatedSrClient.AllowRecord;
        client.ClientGuid = updatedSrClient.ClientGuid;
        client.Coalition = updatedSrClient.Coalition;
        client.LatLngPosition = updatedSrClient.LatLngPosition;
        client.Name = updatedSrClient.Name;
        client.Seat = updatedSrClient.Seat;
        client.DISEntityId = updatedSrClient.DISEntityId;
    }

    private void HandleFullUpdate(NetworkMessage networkMessage, SRClientBase client)
    {
        HandlePartialUpdate(networkMessage, client);

        if (networkMessage.Client.RadioInfo != null)
            client.RadioInfo = networkMessage.Client.RadioInfo;
    }

    private void ShowVersionMistmatchWarning(string serverVersion)
    {
        _ = RaiseAsync(IncompatibleServer, h => h(serverVersion));
    }

    private Task RaiseStatusAsync(TCPClientStatusMessage status)
    {
        return RaiseAsync(StatusChanged, h => h(status));
    }

    private Task RaiseClientAsync(SRClientBase client, bool connected)
    {
        return RaiseAsync(ClientChanged, h => h(client, connected));
    }

    private static async Task RaiseAsync<T>(T handlers, Func<T, Task> call) where T : Delegate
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
            await _tcpClient.GetStream().WriteAsync(bytes);
            //Need to flush?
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

    public async Task RequestDisconnectAsync()
    {
        try
        {
            if (_cts is { } cts) await cts.CancelAsync();
        }
        catch (ObjectDisposedException)
        {
            // it has just ended by itself
        }
    }

    private void Disconnect()
    {
        Logger.Info("Disconnecting from server...");
        _joined = false;

        _lastSent = MonotonicClock.Ticks;

        try
        {
            if (_tcpClient != null)
            {
                _tcpClient?.Close(); // this'll stop the socket blocking
                _tcpClient = null;
                _ = RaiseStatusAsync(new TCPClientStatusMessage(false));
            }
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Error closing tcp client");
        }

        Logger.Info("Disconnected.");
    }
}