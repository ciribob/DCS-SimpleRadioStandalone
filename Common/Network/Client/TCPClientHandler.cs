using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using NLog;
using LogManager = NLog.LogManager;
using Timer = System.Timers.Timer;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;

public class TCPClientHandler : IHandle<DisconnectRequestMessage>, IHandle<UnitUpdateMessage>,
    IHandle<EAMConnectRequestMessage>, IHandle<GatewayUnitUpdateMessage>, IHandle<GatewayUnitDisconnectedMessage>
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly int MAX_DECODE_ERRORS = 5;
    private readonly ConnectedClientsSingleton _clients = ConnectedClientsSingleton.Instance;
    private readonly string _guid;

    private readonly SyncedServerSettings _serverSettings = SyncedServerSettings.Instance;

    private long _lastSent = -1;
    private SRClientBase _playerUnitState;
    private IPEndPoint _serverEndpoint;
    private TcpClient _tcpClient;
    private CancellationTokenSource _cts;

    public TCPClientHandler(string guid, SRClientBase playerUnitState)
    {
        _clients.Clear();
        _guid = guid;
        _playerUnitState = playerUnitState;
    }

    public async Task HandleAsync(DisconnectRequestMessage message, CancellationToken cancellationToken)
    {
        await RequestDisconnectAsync();
    }

    public async Task HandleAsync(EAMConnectRequestMessage eamConnectRequestMessage, CancellationToken cancellationToken)
    {
        _playerUnitState.Name = eamConnectRequestMessage.Name;
        var message = new NetworkMessage
        {
            Client = _playerUnitState,
            ExternalAWACSModePassword = eamConnectRequestMessage.Password,
            MsgType = NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD
        };

        await SendToServerAsync(message);
    }

    public async Task HandleAsync(GatewayUnitDisconnectedMessage message, CancellationToken cancellationToken)
    {
        var clone = message.UnitUpdate.DeepClone();
        clone.GatewayClient = true;

        clone.RadioInfo = null;
        var updateMessage = new NetworkMessage
        {
            Client = clone,
            MsgType = NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT
        };

        await SendToServerAsync(updateMessage);
    }

    public async Task HandleAsync(GatewayUnitUpdateMessage message, CancellationToken cancellationToken)
    {
        if (message.FullUpdate)
        {
            var clone = message.UnitUpdate.DeepClone();
            clone.GatewayClient = true;

            var updateMessage = new NetworkMessage
            {
                Client = clone,
                MsgType = NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE
            };

            var needValidPosition = _serverSettings.GetSettingAsBool(ServerSettingsKeys.DISTANCE_ENABLED) ||
                                    _serverSettings.GetSettingAsBool(ServerSettingsKeys.LOS_ENABLED);

            if (!needValidPosition)
                updateMessage.Client.LatLngPosition = new LatLngPosition();


            await SendToServerAsync(updateMessage);
        }
        else
        {
            var clone = message.UnitUpdate.DeepClone();
            clone.GatewayClient = true;

            var needValidPosition = _serverSettings.GetSettingAsBool(ServerSettingsKeys.DISTANCE_ENABLED) ||
                                    _serverSettings.GetSettingAsBool(ServerSettingsKeys.LOS_ENABLED);


            clone.RadioInfo = null;
            var updateMessage = new NetworkMessage
            {
                Client = clone,
                MsgType = NetworkMessage.MessageType.GATEWAY_CLIENT_METADATA_UPDATE
            };

            if (!needValidPosition)
                updateMessage.Client.LatLngPosition = new LatLngPosition();

            //update state
            await SendToServerAsync(updateMessage);
        }
    }

    public async Task HandleAsync(UnitUpdateMessage message, CancellationToken cancellationToken)
    {
        if (message.FullUpdate)
            await ClientRadioUpdatedAsync(message.UnitUpdate);
        else
            await ClientCoalitionUpdateAsync(message.UnitUpdate);
    }

    private async Task CheckIfIdleTimeOutAsync()
    {
        var timeout = GlobalSettingsStore.Instance.GetClientSetting(GlobalSettingsKeys.IdleTimeOut).IntValue;
        if (_lastSent > 1 && TimeSpan.FromTicks(DateTime.Now.Ticks - _lastSent).TotalSeconds > timeout)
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
        var tcpThread = new Thread(Connect);
        tcpThread.Start();
    }

    private async void Connect()
    {
        _lastSent = DateTime.Now.Ticks;
        using (_cts = new CancellationTokenSource())
        {
            var token = _cts.Token;
            using (_tcpClient = new TcpClient())
            {
                try
                {
                    _tcpClient.SendTimeout = 90000;
                    _tcpClient.NoDelay = true;
                    using (var connectioncts = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                    {
                        using (var linkedcts = CancellationTokenSource.CreateLinkedTokenSource([token, connectioncts.Token]))
                        {
                            // Wait for 10 seconds before aborting connection attempt - no SRS server running/port opened in that case
                            // Also abort if the user decides to cancel.
                            await _tcpClient.ConnectAsync(_serverEndpoint.Address, _serverEndpoint.Port, linkedcts.Token);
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
                        await EventBus.Instance.PublishOnUIThreadAsync(new TCPClientStatusMessage(false,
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
        }

        _cts = null;
    }

    private async Task ClientRadioUpdatedAsync(SRClientBase updatedUnitState)
    {
        Logger.Debug(
            $"Sending Full Update to Server if there is a change or {Constants.CLIENT_UPDATE_INTERVAL_LIMIT} seconds have passed since last update");

        //Only send if there is an actual change
        if (!updatedUnitState.Equals(_playerUnitState)
            || TimeSpan.FromTicks(DateTime.Now.Ticks - _lastSent).TotalSeconds > Constants.CLIENT_UPDATE_INTERVAL_LIMIT)
        {
            _playerUnitState = updatedUnitState;
            var message = new NetworkMessage
            {
                Client = updatedUnitState,
                MsgType = NetworkMessage.MessageType.RADIO_UPDATE
            };

            var needValidPosition = _serverSettings.GetSettingAsBool(ServerSettingsKeys.DISTANCE_ENABLED) ||
                                    _serverSettings.GetSettingAsBool(ServerSettingsKeys.LOS_ENABLED);

            if (needValidPosition)
                message.Client.LatLngPosition = updatedUnitState.LatLngPosition;
            else
                message.Client.LatLngPosition = new LatLngPosition();


            await SendToServerAsync(message);
        }
    }

    private async Task ClientCoalitionUpdateAsync(SRClientBase updatedMetadata)
    {
        Logger.Debug(
            $"Sending Full Update to Server if there is a change or {Constants.CLIENT_UPDATE_INTERVAL_LIMIT} seconds have passed since last update");
        var needValidPosition = _serverSettings.GetSettingAsBool(ServerSettingsKeys.DISTANCE_ENABLED) ||
                                _serverSettings.GetSettingAsBool(ServerSettingsKeys.LOS_ENABLED);

        //only send if there is an actual change to metadata or 60 seconds have passed since last update
        if (!_playerUnitState.MetaDataEquals(updatedMetadata, needValidPosition)
            || TimeSpan.FromTicks(DateTime.Now.Ticks - _lastSent).TotalSeconds > Constants.CLIENT_UPDATE_INTERVAL_LIMIT)
        {
            _playerUnitState.AllowRecord = updatedMetadata.AllowRecord;
            _playerUnitState.Coalition = updatedMetadata.Coalition;
            _playerUnitState.Name = updatedMetadata.Name;
            _playerUnitState.Seat = updatedMetadata.Seat;
            _playerUnitState.LatLngPosition = updatedMetadata.LatLngPosition;

            var message = new NetworkMessage
            {
                Client = updatedMetadata,
                MsgType = NetworkMessage.MessageType.UPDATE
            };

            //double check this doesnt break anything else
            updatedMetadata.RadioInfo = null;

            if (needValidPosition)
                message.Client.LatLngPosition = updatedMetadata.LatLngPosition;
            else
                message.Client.LatLngPosition = new LatLngPosition();

            //update state
            await SendToServerAsync(message);
        }
    }

    private async Task ClientSyncLoopAsync()
    {
        EventBus.Instance.SubscribeOnBackgroundThread(this);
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

                await EventBus.Instance.PublishOnUIThreadAsync(new TCPClientStatusMessage(true, _serverEndpoint));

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
                                    if (!ShortGuid.TryDecode(serverMessage.Client.ClientGuid, out var clientGuid))
                                    {
                                        Logger.Warn($"Ignoring a client with an invalid id: {serverMessage.Client.ClientGuid}");
                                        break;
                                    }

                                    var connectedClient = serverMessage.Client;

                                    //init with LOS true so you can hear them incase of bad DCS install where
                                    //LOS isnt working
                                    connectedClient.LineOfSightLoss = 0.0f;
                                    //0.0 is NO LOSS therefore full Line of sight

                                    _clients[clientGuid] = connectedClient;

                                    srClient = connectedClient;

                                    // Logger.Debug("Received New Client: " + NetworkMessage.MessageType.UPDATE +
                                    //             " From: " +
                                    //             serverMessage.Client.Name + " Coalition: " +
                                    //             serverMessage.Client.Coalition);
                                }

                                await EventBus.Instance.PublishOnBackgroundThreadAsync(new SRClientUpdateMessage(srClient));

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
                                var protocolVersion = Version.Parse(UpdaterChecker.MINIMUM_PROTOCOL_VERSION);

                                SyncedServerSettings.Instance.ServerVersion = serverMessage.Version;

                                if (serverVersion < protocolVersion)
                                {
                                    Logger.Error(
                                        $"Server version ({serverMessage.Version}) older than minimum procotol version ({UpdaterChecker.MINIMUM_PROTOCOL_VERSION}) - disconnecting");

                                    //TODO show warning
                                    ShowVersionMistmatchWarning(serverMessage.Version);

                                    await RequestDisconnectAsync();
                                    break;
                                }

                                if (serverMessage.Clients != null)
                                    foreach (var client in serverMessage.Clients)
                                    {
                                        // Only this one: the others and the server settings still count.
                                        if (!ShortGuid.TryDecode(client.ClientGuid, out var guid))
                                        {
                                            Logger.Warn($"Ignoring a client with an invalid id: {client.ClientGuid}");
                                            continue;
                                        }

                                        //init with LOS true so you can hear them incase of bad DCS install where
                                        //LOS isnt working
                                        client.LineOfSightLoss = 0.0f;
                                        //0.0 is NO LOSS therefore full Line of sight
                                        _clients[guid] = client;

                                        await EventBus.Instance.PublishOnBackgroundThreadAsync(
                                            new SRClientUpdateMessage(client));
                                    }

                                //add server settings
                                _serverSettings.Decode(serverMessage.ServerSettings);
                                break;

                            case NetworkMessage.MessageType.SERVER_SETTINGS:

                                _serverSettings.Decode(serverMessage.ServerSettings);
                                SyncedServerSettings.Instance.ServerVersion = serverMessage.Version;

                                if (!_serverSettings.GetSettingAsBool(ServerSettingsKeys.EXTERNAL_AWACS_MODE))
                                    await EventBus.Instance.PublishOnUIThreadAsync(new EAMDisconnectMessage());

                                break;
                            case NetworkMessage.MessageType.CLIENT_DISCONNECT:

                                SRClientBase outClient;
                                _clients.TryRemove(serverMessage.Client.ClientGuid, out outClient);

                                if (outClient != null)
                                    await EventBus.Instance.PublishOnBackgroundThreadAsync(
                                        new SRClientUpdateMessage(outClient, false));

                                break;
                            case NetworkMessage.MessageType.VERSION_MISMATCH:
                                Logger.Error(
                                    $"Version Mismatch Between Client ({UpdaterChecker.ProtocolVersion}) & Server ({serverMessage.Version}) - Disconnecting");

                                //TODO handle this on the client
                                ShowVersionMistmatchWarning(serverMessage.Version);

                                await RequestDisconnectAsync();
                                break;
                            case NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD:


                                if (serverMessage.Client.Coalition == 0)
                                {
                                    Logger.Info("External AWACS mode authentication failed");
                                    //TODO handle this on the client
                                    await EventBus.Instance.PublishOnUIThreadAsync(new EAMDisconnectMessage());
                                }
                                else
                                {
                                    //TODO handle this on the client
                                    await EventBus.Instance.PublishOnUIThreadAsync(
                                        new EAMConnectedMessage(serverMessage.Client.Coalition));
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
        //TODO handle this on the client
        /*
        MessageBox.Show($"The SRS server you're connecting to is incompatible with this Client. " +
                        $"\n\nMake sure to always run the latest version of the SRS Server & Client" +
                        $"\nClient Version: {UpdaterChecker.FullVersion}",
                        "SRS Server Incompatible",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
        */
        EventBus.Instance.PublishOnUIThreadAsync(new InvalidServerVersionMessage(serverVersion));
    }

    private async Task SendToServerAsync(NetworkMessage message)
    {
        try
        {
            _lastSent = DateTime.Now.Ticks;
            message.Version = UpdaterChecker.ProtocolVersion;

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

    //implement IDispose? To close stuff properly?
    public async Task RequestDisconnectAsync()
    {
        var cts = _cts;
        if (cts != null)
        {
            await cts.CancelAsync().ConfigureAwait(false);
        }
        
    }
    private void Disconnect()
    {
        Logger.Info("Disconnecting from server...");
        EventBus.Instance.Unsubscribe(this);

        _lastSent = DateTime.Now.Ticks;

        try
        {
            if (_tcpClient != null)
            {
                _tcpClient?.Close(); // this'll stop the socket blocking
                _tcpClient = null;
                EventBus.Instance.PublishOnUIThreadAsync(new TCPClientStatusMessage(false));
            }
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Error closing tcp client");
        }

        Logger.Info("Disconnected.");
    }
}