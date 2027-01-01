using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.NetCoreServer;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using NLog;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

public class ServerSync : TcpServer, IHandle<ServerSettingsChangedMessage>
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private readonly HashSet<IPAddress> _bannedIps;

    private readonly ConcurrentDictionary<string, SRClientBase> _clients = new();
    private readonly IEventAggregator _eventAggregator;
    private readonly NatHandler _natHandler;

    private readonly ServerSettingsStore _serverSettings;

    // one line a minute of each kind for what a client can make happen as often as it likes
    private readonly ConcurrentDictionary<LogKind, LogThrottle> _repeated = new();

    internal void LogRepeated(LogKind kind, Action<string> log, string message)
    {
        _repeated.GetOrAdd(kind, _ => new LogThrottle(60_000)).Write(log, message);
    }

    /// <summary>
    ///     Most that can wait to be sent to all clients together: the limit on each one does not bound the total, as
    ///     there is no limit on how many connect. Past it, the ones with the most waiting are disconnected.
    /// </summary>
    internal const long MaxTotalQueuedBytes = 128 * 1024 * 1024;

    private long _nextQueueCheck;

    /// <summary>Called when data is added behind data that is still waiting; looks at the total ten times a second.</summary>
    internal void CheckTotalQueued()
    {
        var now = Environment.TickCount64;
        var next = Interlocked.Read(ref _nextQueueCheck);
        if (now < next || Interlocked.CompareExchange(ref _nextQueueCheck, now + 100, next) != next) return;

        CutSlowestClients(Sessions.Values.OfType<SRSClientSession>(), MaxTotalQueuedBytes);
    }

    internal static void CutSlowestClients(IEnumerable<SRSClientSession> sessions, long maxTotal)
    {
        var queues = sessions.Select(session => (session, bytes: session.QueuedBytes)).Where(q => q.bytes > 0).ToList();
        var total = queues.Sum(q => q.bytes);
        if (total <= maxTotal) return;

        foreach (var (session, bytes) in queues.OrderByDescending(q => q.bytes))
        {
            session.DisconnectSlowClient();
            total -= bytes;
            if (total <= maxTotal) return;
        }
    }

    public ServerSync(ConcurrentDictionary<string, SRClientBase> connectedClients, HashSet<IPAddress> _bannedIps,
        IEventAggregator eventAggregator) : base(IPAddress.Any,
        ServerSettingsStore.Instance.GetServerPort())
    {
        _clients = connectedClients;
        this._bannedIps = _bannedIps;
        _eventAggregator = eventAggregator;
        _eventAggregator.SubscribeOnPublishedThread(this);
        _serverSettings = ServerSettingsStore.Instance;

        OptionKeepAlive = true;
        if (_serverSettings.GetServerSetting(ServerSettingsKeys.UPNP_ENABLED).BoolValue)
        {
            _natHandler = new(_serverSettings.GetServerPort());
        }
    }

    public async Task HandleAsync(ServerSettingsChangedMessage message, CancellationToken token)
    {
        await Task.Run(() =>
        {
            try
            {
                HandleServerSettingsMessage();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Exception Sending Server Settings ");
            }
        });
    }

    protected override TcpSession CreateSession()
    {
        return new SRSClientSession(this, _bannedIps);
    }

    protected override void OnError(SocketError error)
    {
        LogRepeated(LogKind.AcceptError, Logger.Error, $"TCP SERVER ERROR: {error}");
    }

    public async Task StartListeningAsync()
    {
        OptionKeepAlive = true;
        try
        {
            var handler = _natHandler;
            if (handler != null)
            {
                await handler.OpenNATAsync();
            }
            
            Start();
        }
        catch (Exception ex)
        {
            try
            {
                var handler = _natHandler;
                if (handler != null)
                {
                    await handler.CloseNATAsync();
                }
            }
            catch
            {
            }

            Logger.Error(ex, "Unable to start the SRS Server");


            Environment.Exit(0);
        }
    }

    public void HandleDisconnect(SRSClientSession state)
    {
        if (state != null && state.SRSGuid != null)
        {
            Logger.Info("Disconnecting Client");

            //removed
            SRClientBase client;
            _clients.TryRemove(state.SRSGuid, out client);

            if (client != null)
            {
                Logger.Info("Removed Disconnected Client " + state.SRSGuid);

                // this runs on whichever thread closed the connection: nothing above would catch it
                try
                {
                    HandleClientDisconnect(state, client);
                }
                catch (Exception ex)
                {
                    LogRepeated(LogKind.HandlingError, text => Logger.Error(ex, text),
                        "Exception telling the others that a client has gone");
                }
            }

            try
            {
                _eventAggregator.PublishOnUIThreadAsync(
                    new ServerStateMessage(true, new List<SRClientBase>(_clients.Values), state.SRSGuid));
            }
            catch (Exception ex)
            {
                Logger.Info(ex, "Exception Publishing Client Update After Disconnect");
            }
        }
        else
        {
            LogRepeated(LogKind.UnknownClientGone, Logger.Info, "Removed Disconnected Unknown Client");
        }
    }


    public void HandleMessage(SRSClientSession state, NetworkMessage message)
    {
        try
        {
            Logger.Debug($"Received:  Msg - {message.MsgType} from {state.SRSGuid}");

            // Everything from here on goes by the GUID in the message: one without it (or with an absurd one) is not
            // about anybody.
            if (!ClientLimits.HasUsableGuid(message.Client))
            {
                if (message.MsgType != NetworkMessage.MessageType.PING)
                    Logger.Debug($"Ignoring a message that names no client - {message.MsgType}");

                return;
            }

            ClientLimits.Trim(message.Client);

            if (!ApplyGatewayOption(state, message)) return;

            if (!MaySpeakFor(state, message.MsgType, message.Client.ClientGuid)) return;

            // on the message itself, before anything reads it: what is stored and what the others are told
            if (!IsGatewayMessage(message.MsgType) && CoalitionFromPasswordOnly())
                message.Client.Coalition = state.EamCoalition ?? 0;

            if (!IsGatewayMessage(message.MsgType))
            {
                if (!HandleConnectedClient(state, message))
                {
                    LogRepeated(LogKind.InvalidClient, Logger.Info, $"Invalid Client - disconnecting {state.SRSGuid}");
                    // it was not registered: nothing it asked for is done, or the others would be told about it
                    return;
                }
            }

            switch (message.MsgType)
            {
                case NetworkMessage.MessageType.PING:
                    // Do nothing for now
                    break;
                case NetworkMessage.MessageType.UPDATE: //Partial metadata update
                    if (!HandleClientMetaDataUpdate(state, message, true, out var client))
                        if (state.ShouldSendFullRadioUpdate())
                            SendFullRadioUpdate(state, client);

                    break;
                case NetworkMessage.MessageType.RADIO_UPDATE: //Full update with radio info
                    var sent = HandleClientMetaDataUpdate(state, message, false, out var ignore);
                    HandleClientRadioUpdate(state, message, sent);
                    break;
                case NetworkMessage.MessageType.SYNC:
                    HandleRadioClientsSync(state, message);
                    break;
                case NetworkMessage.MessageType.SERVER_SETTINGS:
                    HandleServerSettingsMessage();
                    break;
                case NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD:
                    HandleExternalAWACSModePassword(state, message.ExternalAWACSModePassword, message.Client);
                    break;
                case NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_DISCONNECT:
                    HandleExternalAWACSModeDisconnect(state, message.Client);
                    break;
                case NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE:
                case NetworkMessage.MessageType.GATEWAY_CLIENT_METADATA_UPDATE:
                    //Update Metadata data and send metadata update
                    HandleGatewayClientUpdate(state, message);
                    break;
                case NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT:
                    HandleGatewayClientDisconnect(state, message.Client);
                    break;
                default:
                    LogRepeated(LogKind.UnknownType, Logger.Warn, "Recevied unknown message type");
                    break;
            }
        }
        catch (Exception ex)
        {
            LogRepeated(LogKind.HandlingError, text => Logger.Error(ex, text), "Exception Handling Message " + ex.Message);
        }
    }

    private static bool IsGatewayMessage(NetworkMessage.MessageType type)
    {
        return type is NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE
            or NetworkMessage.MessageType.GATEWAY_CLIENT_METADATA_UPDATE
            or NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT;
    }

    /// <summary>
    ///     The handlers act on the GUID written in the message, and every client is told everybody else's. So a
    ///     connection speaks for one client only, and a gateway never for a client that has a connection of its own.
    /// </summary>
    private bool MaySpeakFor(SRSClientSession state, NetworkMessage.MessageType type, string guid)
    {
        if (IsGatewayMessage(type))
        {
            if (_clients.TryGetValue(guid, out var held) && held.ClientSession != Guid.Empty)
                return Refuse(state, LogKind.ForeignGuid, "Ignoring a gateway message about a connected client");

            // what a gateway carries is removed when its connection closes
            if (type != NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT)
                state.GatewayClients[guid] = guid;

            return true;
        }

        // CHECK_CLIENT_ADDRESS: a connected client is only taken from the address it connected from
        if (CheckClientAddress() && _clients.TryGetValue(guid, out var owner) && owner.ClientSession != state.Id &&
            !GatewayPolicy.SameMachine(owner.ConnectionAddress, state.RemoteEndPoint?.Address))
        {
            Refuse(state, LogKind.OtherAddress,
                "Disconnecting: the GUID belongs to a client connected from another address");
            // closed rather than ignored, so that a player whose address has changed sees it and can act
            state.Disconnect();
            return false;
        }

        state.BoundGuid ??= guid;

        return string.Equals(state.BoundGuid, guid, StringComparison.Ordinal) ||
               Refuse(state, LogKind.ForeignGuid, "Ignoring a message about another client's GUID");
    }

    private bool CheckClientAddress()
    {
        return _serverSettings.GetGeneralSetting(ServerSettingsKeys.CHECK_CLIENT_ADDRESS).BoolValue;
    }

    private bool Refuse(SRSClientSession state, LogKind kind, string what)
    {
        LogRepeated(kind, Logger.Warn, $"{what} - IP {state.RemoteEndPoint?.Address}");
        return false;
    }

    /// <summary>
    ///     GATEWAY_LOCAL_ONLY: gateways are programs on the server's own machine. A client that says "Gateway" is sent
    ///     every transmission, so from another machine the flag is cleared and gateway messages are ignored. False if
    ///     the message is not to be handled.
    /// </summary>
    private bool ApplyGatewayOption(SRSClientSession state, NetworkMessage message)
    {
        if (!_serverSettings.GetGeneralSetting(ServerSettingsKeys.GATEWAY_LOCAL_ONLY).BoolValue ||
            GatewayPolicy.IsLoopback(state.RemoteEndPoint?.Address))
            return true;

        if (IsGatewayMessage(message.MsgType))
            return Refuse(state, LogKind.RemoteGateway, "Ignoring a gateway message from another machine");

        if (message.Client.Gateway)
        {
            message.Client.Gateway = false;
            Refuse(state, LogKind.RemoteGateway, "Ignoring the Gateway flag of a client on another machine");
        }

        return true;
    }

    /// <summary>
    ///     EAM_COALITION_FROM_PASSWORD_ONLY, which only means something while External AWACS Mode is on: a client is in
    ///     the coalition its password gave it, and in none (0) without one, whatever it says.
    /// </summary>
    private bool CoalitionFromPasswordOnly()
    {
        return _serverSettings.GetGeneralSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE).BoolValue &&
               _serverSettings.GetGeneralSetting(ServerSettingsKeys.EAM_COALITION_FROM_PASSWORD_ONLY).BoolValue;
    }

    private void HandleGatewayClientDisconnect(SRSClientSession state, SRClientBase disconnectedClient)
    {
        state.GatewayClients.TryRemove(disconnectedClient.ClientGuid, out _);
        if (_clients.TryRemove(disconnectedClient.ClientGuid, out _))
        {
            Logger.Info("Removed Disconnected Gateway Client " + disconnectedClient.ClientGuid);

            var message = new NetworkMessage
            {
                Client = disconnectedClient.DeepClone(),
                MsgType = NetworkMessage.MessageType.CLIENT_DISCONNECT
            };

            Multicast(message.Encode());

            try
            {
                _eventAggregator.PublishOnUIThreadAsync(
                    new ServerStateMessage(true, new List<SRClientBase>(_clients.Values), state.SRSGuid));
            }
            catch (Exception ex)
            {
                Logger.Info(ex, "Exception Publishing Client Update After Disconnect");
            }
        }
    }

    private void HandleGatewayClientUpdate(SRSClientSession state, NetworkMessage message)
    {
        SRClientBase client;
        if (!_clients.TryGetValue(message.Client.ClientGuid, out client))
        {
            client = message.Client.DeepClone();
            // the voice of a unit comes from the gateway that carries it
            client.ConnectionAddress = state.RemoteEndPoint?.Address;
            _clients[message.Client.ClientGuid] = client;

            // closed from another thread meanwhile: its units may have been removed before this one was there
            Interlocked.MemoryBarrier();
            if (state.IsClosed)
            {
                _clients.TryRemove(new KeyValuePair<string, SRClientBase>(message.Client.ClientGuid, client));
                return;
            }
        }

        if (message.Client.LatLngPosition == null) message.Client.LatLngPosition = new LatLngPosition();

        if (message.MsgType == NetworkMessage.MessageType.GATEWAY_CLIENT_METADATA_UPDATE)
        {
            bool changed = !client.MetaDataEquals(message.Client, true);

            if (changed)
            {
                //copy the data we need
                client.Name = message.Client.Name;
                client.Coalition = message.Client.Coalition;
                client.LatLngPosition = message.Client.LatLngPosition;
                client.Seat = message.Client.Seat;
                client.AllowRecord = message.Client.AllowRecord;

                //send update to everyone
                //Remove Client Radio Info
                var replyMessage = new NetworkMessage
                {
                    MsgType = NetworkMessage.MessageType.UPDATE,
                    Client = new SRClientBase
                    {
                        ClientGuid = client.ClientGuid,
                        Coalition = client.Coalition,
                        Name = client.Name,
                        LatLngPosition = client.LatLngPosition,
                        Seat = client.Seat,
                        AllowRecord = client.AllowRecord,
                        Gateway = client.Gateway,
                        DISEntityId = client.DISEntityId,
                        //remove radios
                        RadioInfo = null
                    }
                };

                Multicast(replyMessage.Encode());
                _eventAggregator.PublishOnUIThreadAsync(new ServerStateMessage(true,
                    new List<SRClientBase>(_clients.Values)));
            }
        }
        else if (message.MsgType == NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE)
        {
            var replyMessage = new NetworkMessage
            {
                MsgType = NetworkMessage.MessageType.RADIO_UPDATE,
                Client = new SRClientBase
                {
                    ClientGuid = client.ClientGuid,
                    Coalition = client.Coalition,
                    Name = client.Name,
                    LatLngPosition = client.LatLngPosition,
                    RadioInfo = client.RadioInfo, //send radio info
                    Seat = client.Seat,
                    DISEntityId = client.DISEntityId,
                    Gateway = client.Gateway,
                    AllowRecord = client.AllowRecord
                }
            };
            Multicast(replyMessage.Encode());

            _eventAggregator.PublishOnUIThreadAsync(new ServerStateMessage(true,
                new List<SRClientBase>(_clients.Values)));
        }
    }

    private bool HandleConnectedClient(SRSClientSession state, NetworkMessage message)
    {
        var srClient = message.Client;
        if (!_clients.ContainsKey(srClient.ClientGuid))
        {
            var clientIp = state.RemoteEndPoint;
            if (!Version.TryParse(message.Version, out var clientVersion))
            {
                LogRepeated(LogKind.Unversioned, Logger.Warn,
                    "Disconnecting Unversioned Client -  " + clientIp.Address + " " + clientIp.Port);
                state.Disconnect();
                return false;
            }

            var protocolVersion = Version.Parse(UpdaterChecker.MINIMUM_PROTOCOL_VERSION);

            if (clientVersion < protocolVersion)
            {
                LogRepeated(LogKind.UnsupportedVersion, Logger.Warn,
                    $"Disconnecting Unsupported  Client Version - Version {clientVersion} IP {clientIp.Address} Port {clientIp.Port}");
                HandleVersionMismatch(state);

                //close socket after
                state.Disconnect();

                return false;
            }

            //add to proper list
            srClient.ConnectionAddress = clientIp?.Address;
            // set before anyone can see the entry: it is what says this client has a connection of its own
            srClient.ClientSession = state.Id;
            _clients[srClient.ClientGuid] = srClient;

            state.SRSGuid = srClient.ClientGuid;

            // closed from another thread meanwhile: HandleDisconnect may have run before there was anything to remove
            Interlocked.MemoryBarrier();
            if (state.IsClosed)
            {
                _clients.TryRemove(new KeyValuePair<string, SRClientBase>(srClient.ClientGuid, srClient));
                return false;
            }


            _eventAggregator.PublishOnUIThreadAsync(new ServerStateMessage(true,
                new List<SRClientBase>(_clients.Values)));
        }

        return true;
    }

    private void HandleServerSettingsMessage()
    {
        //send server settings
        var replyMessage = new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.SERVER_SETTINGS,
            ServerSettings = _serverSettings.ToDictionary()
        };

        Multicast(replyMessage.Encode());
    }

    private void HandleVersionMismatch(SRSClientSession session)
    {
        //send server settings
        var replyMessage = new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.VERSION_MISMATCH
        };
        if (session.Socket != null) session.Socket.SendTimeout = 1000;
        session.Send(replyMessage.Encode());
    }

    private bool HandleClientMetaDataUpdate(SRSClientSession session, NetworkMessage message, bool send,
        out SRClientBase client)
    {
        var changed = false;
        if (_clients.TryGetValue(session.SRSGuid, out client))
            if (client != null)
            {
                if (message.Client.LatLngPosition == null) message.Client.LatLngPosition = new LatLngPosition();

                changed = !client.MetaDataEquals(message.Client, true);

                //check timeout
                if (changed || session.ShouldSendMetadataUpdate())
                {
                    //copy the data we need
                    client.Name = message.Client.Name;
                    client.Coalition = message.Client.Coalition;
                    client.LatLngPosition = message.Client.LatLngPosition;
                    client.Seat = message.Client.Seat;
                    client.AllowRecord = message.Client.AllowRecord;
                    client.DISEntityId = message.Client.DISEntityId;

                    //send update to everyone
                    //Remove Client Radio Info
                    var replyMessage = new NetworkMessage
                    {
                        MsgType = NetworkMessage.MessageType.UPDATE,
                        Client = new SRClientBase
                        {
                            ClientGuid = client.ClientGuid,
                            Coalition = client.Coalition,
                            Name = client.Name,
                            LatLngPosition = client.LatLngPosition,
                            Seat = client.Seat,
                            AllowRecord = client.AllowRecord,
                            Gateway = client.Gateway,
                            DISEntityId = client.DISEntityId,
                            //remove radios
                            RadioInfo = null
                        }
                    };

                    if (send)
                    {
                        //Client state updated
                        Multicast(replyMessage.Encode());
                        session.LastMetaDataSent = DateTime.Now.Ticks;
                        _eventAggregator.PublishOnUIThreadAsync(new ServerStateMessage(true,
                            new List<SRClientBase>(_clients.Values)));
                    }
                }
            }

        return changed;
    }

    private void HandleClientDisconnect(SRSClientSession srsSession, SRClientBase client)
    {
        var message = new NetworkMessage
        {
            Client = client,
            MsgType = NetworkMessage.MessageType.CLIENT_DISCONNECT
        };

        MulticastAllExeceptOne(message.Encode(), srsSession.Id);

        if (!srsSession.GatewayClients.IsEmpty)
        {
            var gatewayClients = _clients.Values.Where(connectedClient => connectedClient.GatewayClient).ToList();
            //find all gateway clients and remove - currently assume only one gateway per server

            foreach (var gatewayClientGuid in srsSession.GatewayClients.Keys)
            {
                if (_clients.TryRemove(gatewayClientGuid, out var gatewayClient))
                {
                    Logger.Info("Removed Gateway Client " + gatewayClient.ClientGuid);
                    MulticastAllExeceptOne(new NetworkMessage
                    {
                        Client = gatewayClient,
                        MsgType = NetworkMessage.MessageType.CLIENT_DISCONNECT
                    }.Encode(), srsSession.Id);
                }
            }
        }

        try
        {
            srsSession.Dispose();
        }
        catch (Exception)
        {
            // ignored
        }
    }

    private void HandleClientRadioUpdate(SRSClientSession session, NetworkMessage message, bool send)
    {
        if (_clients.TryGetValue(session.SRSGuid, out var client))
            if (client != null)
            {
                var changed = false;

                //shouldnt be the case but just incase...
                if (message.Client.RadioInfo == null)
                {
                    message.Client.RadioInfo = new PlayerRadioInfoBase();
                    changed = true;
                }
                else
                {
                    changed = !client.RadioInfo.Equals(message.Client.RadioInfo);
                }

                client.RadioInfo = message.Client.RadioInfo;

                var lastSent = new TimeSpan(DateTime.Now.Ticks - session.LastFullRadioSent);

                //send update to everyone
                if (send || changed || lastSent.TotalSeconds > Constants.CLIENT_UPDATE_INTERVAL_LIMIT - 5)
                    SendFullRadioUpdate(session, client);
            }
    }

    private void SendFullRadioUpdate(SRSClientSession session, SRClientBase client)
    {
        var replyMessage = new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.RADIO_UPDATE,
            Client = new SRClientBase
            {
                ClientGuid = client.ClientGuid,
                Coalition = client.Coalition,
                Name = client.Name,
                LatLngPosition = client.LatLngPosition,
                RadioInfo = client.RadioInfo, //send radio info
                Seat = client.Seat,
                DISEntityId = client.DISEntityId,
                Gateway = client.Gateway,
                AllowRecord = client.AllowRecord
            }
        };
        Multicast(replyMessage.Encode());
        //marks both as metadata is included in full radio
        session.LastFullRadioSent = DateTime.Now.Ticks;
        _eventAggregator.PublishOnUIThreadAsync(new ServerStateMessage(true,
            new List<SRClientBase>(_clients.Values)));
    }

    private void HandleRadioClientsSync(SRSClientSession session, NetworkMessage message)
    {
        //store new client
        var replyMessage = new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.SYNC,
            Clients = new List<SRClientBase>(_clients.Values),
            ServerSettings = _serverSettings.ToDictionary(),
            Version = UpdaterChecker.ProtocolVersion
        };

        session.SendAsync(replyMessage.Encode());

        //send update to everyone
        var update = new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.RADIO_UPDATE,
            Client = new SRClientBase
            {
                ClientGuid = message.Client.ClientGuid,
                RadioInfo = message.Client.RadioInfo,
                Name = message.Client.Name,
                Coalition = message.Client.Coalition,
                Seat = message.Client.Seat,
                DISEntityId = message.Client.DISEntityId,
                Gateway = message.Client.Gateway,
                LatLngPosition = message.Client.LatLngPosition,
                AllowRecord = message.Client.AllowRecord
            }
        };

        Multicast(update.Encode());
    }

    private void HandleExternalAWACSModePassword(SRSClientSession session, string password, SRClientBase client)
    {
        // Response of clientCoalition = 0 indicates authentication success (or external AWACS mode disabled)
        var clientCoalition = 0;
        if (_serverSettings.GetGeneralSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE).BoolValue
            && !string.IsNullOrWhiteSpace(password))
        {
            if (_serverSettings.GetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_BLUE_PASSWORD)
                    .StringValue == password)
                clientCoalition = 2;
            else if (_serverSettings.GetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_RED_PASSWORD)
                         .StringValue == password) clientCoalition = 1;
        }

        session.EamCoalition = clientCoalition;

        if (_clients.ContainsKey(client.ClientGuid))
        {
            _clients[client.ClientGuid].Coalition = clientCoalition;
            _clients[client.ClientGuid].Name = client.Name;

            _eventAggregator.PublishOnUIThreadAsync(new ServerStateMessage(true,
                new List<SRClientBase>(_clients.Values)));
        }

        var replyMessage = new NetworkMessage
        {
            Client = new SRClientBase
            {
                Coalition = clientCoalition
            },
            MsgType = NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD
        };

        session.SendAsync(replyMessage.Encode());

        var message = new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.UPDATE,
            Client = new SRClientBase
            {
                ClientGuid = client.ClientGuid,
                Coalition = clientCoalition,
                Name = client.Name,
                LatLngPosition = client.LatLngPosition,
                Seat = client.Seat,
                AllowRecord = client.AllowRecord,
                Gateway = client.Gateway,
                DISEntityId = client.DISEntityId,
            }
        };

        Multicast(message.Encode());
    }

    private void HandleExternalAWACSModeDisconnect(SRSClientSession session, SRClientBase client)
    {
        session.EamCoalition = null;
        // the message was given the coalition the client is now leaving
        if (CoalitionFromPasswordOnly()) client.Coalition = 0;

        if (_clients.ContainsKey(client.ClientGuid))
        {
            _clients[client.ClientGuid].Coalition = 0;
            _clients[client.ClientGuid].Name = "";

            _eventAggregator.PublishOnUIThreadAsync(new ServerStateMessage(true,
                new List<SRClientBase>(_clients.Values)));

            var message = new NetworkMessage
            {
                MsgType = NetworkMessage.MessageType.RADIO_UPDATE,
                Client = new SRClientBase
                {
                    ClientGuid = client.ClientGuid,
                    Coalition = client.Coalition,
                    Name = client.Name,
                    RadioInfo = new PlayerRadioInfoBase(),
                    LatLngPosition = client.LatLngPosition,
                    Seat = client.Seat,
                    AllowRecord = client.AllowRecord,
                    Gateway = client.Gateway,
                    DISEntityId = client.DISEntityId,
                }
            };

            MulticastAllExeceptOne(message.Encode(), session.Id);
        }
    }

    public void RequestStop()
    {
        try
        {
            _natHandler?.CloseNATAsync();
        }
        catch
        {
        }

        try
        {
            DisconnectAll();
            Stop();
            _clients.Clear();
        }
        catch (Exception)
        {
        }
    }
}