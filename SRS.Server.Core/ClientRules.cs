using System;
using System.Collections.Concurrent;
using System.Linq;
using NLog;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;
using MessageType = SRS.Protocol.NetworkMessage.MessageType;

namespace SRS.Server.Core;

/// <summary>
///     Who may join, what each message does, and who is told about it. Knows nothing of sockets.
/// </summary>
/// <remarks>
///     GUIDs are public (everyone gets the client list), so a GUID in a message proves nothing. A connection may only act
///     for the client it joined as, or for gateway clients that it created itself.
/// </remarks>
internal sealed class ClientRules(
    ConcurrentDictionary<string, ServerClient> clients,
    IClientConnections connections,
    ServerSettingsStore settings,
    ServerEvents events)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly Version OldestVersion = Version.Parse(SRSVersion.MinimumProtocol);

    // Everyone is told about a client again after this time, even if nothing changed
    private static readonly long RepeatAfter =
        TimeSpan.FromSeconds(Constants.CLIENT_UPDATE_INTERVAL_LIMIT - 5).Ticks;

    public void Handle(IClientConnection connection, NetworkMessage message)
    {
        // older programs leave it out
        if (message.Client != null && message.MsgType is MessageType.UPDATE or MessageType.RADIO_UPDATE
                or MessageType.GATEWAY_CLIENT_FULL_UPDATE or MessageType.GATEWAY_CLIENT_METADATA_UPDATE)
            message.Client.LatLngPosition ??= new LatLngPosition();
        // every voice packet looks at them
        if (message.Client?.RadioInfo is { radios: null } info) info.radios = new PlayerRadioInfoBase().radios;

        var forGatewayClient = message.MsgType is MessageType.GATEWAY_CLIENT_FULL_UPDATE
            or MessageType.GATEWAY_CLIENT_METADATA_UPDATE or MessageType.GATEWAY_CLIENT_DISCONNECT;
        if (!(forGatewayClient ? HasJoined(connection) : SpeaksForItself(connection, message)))
        {
            Logger.Info($"Ignoring {message.MsgType} for {message.Client?.ClientGuid} from {connection.State.ClientGuid}");
            return;
        }

        switch (message.MsgType)
        {
            case MessageType.PING:
                break;
            case MessageType.UPDATE:
                UpdateMetadata(connection, message.Client);
                break;
            case MessageType.RADIO_UPDATE:
                UpdateRadios(connection, message.Client);
                break;
            case MessageType.SYNC:
                SendEverything(connection);
                Announce(MessageType.RADIO_UPDATE, message.Client, message.Client.RadioInfo);
                break;
            case MessageType.SERVER_SETTINGS:
                SendSettings();
                break;
            case MessageType.EXTERNAL_AWACS_MODE_PASSWORD:
                StartExternalAwacs(connection, message.Client, message.ExternalAWACSModePassword);
                break;
            case MessageType.EXTERNAL_AWACS_MODE_DISCONNECT:
                EndExternalAwacs(connection, message.Client);
                break;
            case MessageType.GATEWAY_CLIENT_FULL_UPDATE:
            case MessageType.GATEWAY_CLIENT_METADATA_UPDATE:
                UpdateGatewayClient(connection, message.Client, message.MsgType == MessageType.GATEWAY_CLIENT_FULL_UPDATE);
                break;
            case MessageType.GATEWAY_CLIENT_DISCONNECT:
                RemoveGatewayClient(connection, message.Client);
                break;
            default:
                Logger.Warn($"Received unknown message type {message.MsgType}");
                break;
        }
    }

    public void HandleDisconnect(IClientConnection connection)
    {
        var guid = connection.State.ClientGuid;
        if (guid == null)
        {
            Logger.Info("Removed Disconnected Unknown Client");
            return;
        }

        // unless a reconnect has already replaced it
        if (clients.TryGetValue(guid, out var client) && client.Session == connection.Id &&
            clients.TryRemove(guid, out _))
        {
            Logger.Info("Removed Disconnected Client " + guid);
            SayGoodbye(client, connection.Id);

            foreach (var gatewayClient in connection.State.GatewayClients.Keys)
                if (clients.TryRemove(gatewayClient, out var removed))
                {
                    Logger.Info("Removed Gateway Client " + gatewayClient);
                    SayGoodbye(removed, connection.Id);
                }
        }

        events.RaiseChanged();
    }

    public void SendSettings()
    {
        SendToAll(new NetworkMessage
        {
            MsgType = MessageType.SERVER_SETTINGS, ServerSettings = settings.ToClientSettings()
        });
    }

    // ---- joining ----

    /// <summary>
    ///     Whether the message is about the client this connection joined as, joining it first if it's new.
    /// </summary>
    private bool SpeaksForItself(IClientConnection connection, NetworkMessage message)
    {
        var client = message.Client;
        if (string.IsNullOrEmpty(client?.ClientGuid)) return false; // a PING, or junk

        var state = connection.State;
        if (state.ClientGuid != null) return state.ClientGuid == client.ClientGuid && clients.ContainsKey(client.ClientGuid);

        if (!HasSupportedVersion(connection, message.Version)) return false;

        // metadata updates carry no radios, so use the ones from the SYNC if we were waiting to join
        client.RadioInfo ??= state.PendingClient?.RadioInfo ?? new PlayerRadioInfoBase();
        if (TryJoin(connection, client) || TryReplaceOldConnection(connection, client)) return true;

        // Someone at another address has this GUID: this is an impostor, or a client whose IP changed. Answer a SYNC so a
        // real client can carry on, but don't let it change or announce anything until the old connection has gone.
        if (message.MsgType == MessageType.SYNC)
        {
            state.PendingClient = client;
            SendEverything(connection);
        }

        return false;
    }

    /// <summary>
    ///     Whether this connection has joined as a client. One that was waiting for its GUID joins here, if it is free now.
    /// </summary>
    private bool HasJoined(IClientConnection connection)
    {
        var state = connection.State;
        if (state.ClientGuid == null && state.PendingClient != null) TryJoin(connection, state.PendingClient);
        return state.ClientGuid != null;
    }

    private static bool HasSupportedVersion(IClientConnection connection, string version)
    {
        if (version == null)
        {
            Logger.Warn($"Disconnecting Unversioned Client - {connection.Address}");
            connection.Disconnect();
            return false;
        }

        if (Version.Parse(version) >= OldestVersion) return true;

        Logger.Warn($"Disconnecting Unsupported Client Version - Version {version} IP {connection.Address}");
        connection.Send(new NetworkMessage { MsgType = MessageType.VERSION_MISMATCH }.Encode());
        connection.Disconnect();
        return false;
    }

    private bool TryJoin(IClientConnection connection, SRClientBase client)
    {
        if (!clients.TryAdd(client.ClientGuid, new ServerClient(client, connection.Id, connection.Address)))
            return false;

        connection.State.ClientGuid = client.ClientGuid;
        connection.State.PendingClient = null;
        events.RaiseChanged();
        return true;
    }

    /// <summary>
    ///     From the same IP it's the client reconnecting before the server noticed its old connection die (GUIDs are new on
    ///     every launch), so it takes over. This has to happen now: the DIS gateway registers each of its clients only
    ///     once, right after connecting.
    /// </summary>
    private bool TryReplaceOldConnection(IClientConnection connection, SRClientBase client)
    {
        if (!clients.TryGetValue(client.ClientGuid, out var existing)
            || !Equals(existing.SessionAddress, connection.Address)
            || connections.Find(existing.Session) is not { } old) return false;

        Logger.Info($"{client.ClientGuid} reconnected - closing its old session");
        old.Disconnect();
        if (!TryJoin(connection, client)) return false;

        // its first ping may have come before this message. The next one is 15 seconds away
        if (clients.TryGetValue(client.ClientGuid, out var joined)) joined.VoipPort ??= existing.VoipPort;
        return true;
    }

    // ---- what a client says about itself ----

    private void UpdateMetadata(IClientConnection connection, SRClientBase update)
    {
        if (!clients.TryGetValue(connection.State.ClientGuid, out var client)) return;

        var changed = !client.MetaDataEquals(update, true);
        client.CopyMetadataFrom(update);

        if (changed || IsDue(connection.State.MetadataSentAt))
        {
            Announce(MessageType.UPDATE, client, null);
            connection.State.MetadataSentAt = MonotonicClock.Ticks;
            events.RaiseChanged();
        }

        if (!changed && IsDue(connection.State.RadiosSentAt)) AnnounceRadios(connection, client);
    }

    private void UpdateRadios(IClientConnection connection, SRClientBase update)
    {
        if (!clients.TryGetValue(connection.State.ClientGuid, out var client)) return;

        var changed = !client.MetaDataEquals(update, true) || !client.RadioInfo.Equals(update.RadioInfo);
        client.CopyMetadataFrom(update);
        client.RadioInfo = update.RadioInfo ?? new PlayerRadioInfoBase();

        if (changed || IsDue(connection.State.RadiosSentAt)) AnnounceRadios(connection, client);
    }

    private void AnnounceRadios(IClientConnection connection, ServerClient client)
    {
        Announce(MessageType.RADIO_UPDATE, client, client.RadioInfo);
        connection.State.RadiosSentAt = connection.State.MetadataSentAt = MonotonicClock.Ticks;
        events.RaiseChanged();
    }

    private static bool IsDue(long sentAt)
    {
        return MonotonicClock.Ticks - sentAt > RepeatAfter;
    }

    // ---- external AWACS mode ----

    private void StartExternalAwacs(IClientConnection connection, SRClientBase client, string password)
    {
        var coalition = CoalitionFor(password);
        if (clients.TryGetValue(client.ClientGuid, out var known))
        {
            known.Coalition = coalition;
            known.Name = client.Name;
            events.RaiseChanged();
        }

        connection.Send(new NetworkMessage
        {
            MsgType = MessageType.EXTERNAL_AWACS_MODE_PASSWORD, Client = new SRClientBase { Coalition = coalition }
        }.Encode());

        client.Coalition = coalition;
        Announce(MessageType.UPDATE, client, null);
    }

    /// <summary>0 when the password is wrong or the mode is off.</summary>
    private int CoalitionFor(string password)
    {
        var current = settings.Current;
        if (!current.ExternalAwacsMode || string.IsNullOrWhiteSpace(password)) return 0;
        if (current.ExternalAwacsBluePassword == password) return 2;
        return current.ExternalAwacsRedPassword == password ? 1 : 0;
    }

    private void EndExternalAwacs(IClientConnection connection, SRClientBase client)
    {
        if (!clients.TryGetValue(client.ClientGuid, out var known)) return;

        known.Coalition = 0;
        known.Name = "";
        events.RaiseChanged();

        Announce(MessageType.RADIO_UPDATE, client, new PlayerRadioInfoBase(), connection.Id);
    }

    // ---- those a gateway speaks for ----

    private void UpdateGatewayClient(IClientConnection connection, SRClientBase update, bool full)
    {
        var guid = update.ClientGuid;
        if (!clients.TryGetValue(guid, out var client))
        {
            client = new ServerClient(update, Guid.Empty, connection.Address);
            if (!clients.TryAdd(guid, client)) return; // someone else took the GUID just now

            connection.State.GatewayClients[guid] = true;
        }
        else if (!connection.State.GatewayClients.ContainsKey(guid))
        {
            // a real player, or another gateway's client
            Logger.Warn($"Ignoring gateway update for {guid} - not created by {connection.State.ClientGuid}");
            return;
        }

        if (!full && client.MetaDataEquals(update, true)) return;

        client.CopyMetadataFrom(update);
        if (full) client.RadioInfo = update.RadioInfo ?? client.RadioInfo;

        Announce(full ? MessageType.RADIO_UPDATE : MessageType.UPDATE, client, full ? client.RadioInfo : null);
        events.RaiseChanged();
    }

    private void RemoveGatewayClient(IClientConnection connection, SRClientBase client)
    {
        var guid = client.ClientGuid;
        if (!connection.State.GatewayClients.TryRemove(guid, out _))
        {
            Logger.Warn($"Ignoring gateway disconnect for {guid} - not created by {connection.State.ClientGuid}");
            return;
        }

        if (!clients.TryRemove(guid, out _)) return;

        Logger.Info("Removed Disconnected Gateway Client " + guid);
        SayGoodbye(client);
        events.RaiseChanged();
    }

    // ---- telling others ----

    /// <summary>All clients and settings, for a connection that has just joined.</summary>
    private void SendEverything(IClientConnection connection)
    {
        connection.Send(new NetworkMessage
        {
            MsgType = MessageType.SYNC,
            Clients = clients.Values.ToList<SRClientBase>(),
            ServerSettings = settings.ToClientSettings()
        }.Encode());
    }

    private void Announce(MessageType type, SRClientBase client, PlayerRadioInfoBase radios, Guid? except = null)
    {
        var copy = new SRClientBase { ClientGuid = client.ClientGuid, Gateway = client.Gateway, RadioInfo = radios };
        copy.CopyMetadataFrom(client);
        SendToAll(new NetworkMessage { MsgType = type, Client = copy }, except);
    }

    private void SayGoodbye(SRClientBase client, Guid? except = null)
    {
        SendToAll(new NetworkMessage { MsgType = MessageType.CLIENT_DISCONNECT, Client = client }, except);
    }

    private void SendToAll(NetworkMessage message, Guid? except = null)
    {
        connections.SendToAll(message.Encode(), except);
    }
}
