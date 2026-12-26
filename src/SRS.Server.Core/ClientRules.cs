using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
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
    ISettingsStore<ServerSettings> settings,
    ServerPresets presets,
    ServerEvents events)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly LogLimiter Repeated = new(Logger);
    private static readonly Version OldestVersion = Version.Parse(SRSVersion.MinimumProtocol);

    // Held while something is written and handed over. Otherwise someone who joins could get a change first, and then an
    // older list that undoes it
    private readonly Lock _order = new();

    private readonly Dictionary<IPAddress, int> _wrongPasswords = new();
    private volatile Tuple<string, AddressList> _gatewayAddresses = new("", new AddressList("")); // from several threads
    private readonly Allowance _settingsAnswers = new(ClientLimits.AnswerBurst, ClientLimits.AnswersPerSecond);
    private long _wrongPasswordsSince;

    // Everyone is told about a client again after this time, even if nothing changed
    private static readonly long RepeatAfter =
        TimeSpan.FromSeconds(Constants.CLIENT_UPDATE_INTERVAL_LIMIT - 5).Ticks;

    public void Handle(IClientConnection connection, NetworkMessage message)
    {
        // older programs leave it out
        if (message.Client != null && message.MsgType is MessageType.UPDATE or MessageType.RADIO_UPDATE
                or MessageType.GATEWAY_CLIENT_FULL_UPDATE or MessageType.GATEWAY_CLIENT_METADATA_UPDATE)
            message.Client.LatLngPosition ??= new LatLngPosition();
        if (message.Client != null) ClientLimits.Apply(message.Client);

        var forGatewayClient = message.MsgType is MessageType.GATEWAY_CLIENT_FULL_UPDATE
            or MessageType.GATEWAY_CLIENT_METADATA_UPDATE or MessageType.GATEWAY_CLIENT_DISCONNECT;
        if ((forGatewayClient || message.Client is { Gateway: true }) && !MayBeGateway(connection))
        {
            if (forGatewayClient) return;
            message.Client!.Gateway = false; // it can stay, and hears what its radios hear
        }

        if (message.MsgType == MessageType.EXTERNAL_AWACS_MODE_DISCONNECT) connection.State.ExternalAWACSCoalition = null;
        if (!forGatewayClient && message.Client != null && settings.Current is { ExternalAWACSMode: true, CoalitionFromPasswordOnly: true })
            message.Client.Coalition = connection.State.ExternalAWACSCoalition ?? 0;

        if (!(forGatewayClient ? HasJoined(connection) : SpeaksForItself(connection, message)))
        {
            // anybody can cause these, as often as they like
            Logger.Debug($"Ignoring {message.MsgType} from {connection.State.ClientGuid}");
            return;
        }

        // SpeaksForItself is only true with a client
        var client = message.Client ?? new ClientData { ClientGuid = "" };
        switch (message.MsgType)
        {
            case MessageType.PING:
                break;
            case MessageType.UPDATE:
                UpdateMetadata(connection, client);
                break;
            case MessageType.RADIO_UPDATE:
                UpdateRadios(connection, client);
                break;
            case MessageType.SYNC:
                if (!connection.State.Lists.Take()) break;
                SendEverything(connection);
                Announce(MessageType.RADIO_UPDATE, client, client.RadioInfo);
                break;
            case MessageType.SERVER_SETTINGS:
                if (!_settingsAnswers.Take()) break;
                SendSettings();
                break;
            case MessageType.EXTERNAL_AWACS_MODE_PASSWORD:
                StartExternalAWACS(connection, client, message.ExternalAWACSModePassword);
                break;
            case MessageType.EXTERNAL_AWACS_MODE_DISCONNECT:
                EndExternalAWACS(connection, client);
                break;
            case MessageType.GATEWAY_CLIENT_FULL_UPDATE:
            case MessageType.GATEWAY_CLIENT_METADATA_UPDATE:
                UpdateGatewayClient(connection, client, message.MsgType == MessageType.GATEWAY_CLIENT_FULL_UPDATE);
                break;
            case MessageType.GATEWAY_CLIENT_DISCONNECT:
                RemoveGatewayClient(connection, client);
                break;
            default:
                Repeated.Warn("unknown type", $"Received unknown message type {message.MsgType}");
                break;
        }
    }

    public void HandleDisconnect(IClientConnection connection)
    {
        var guid = connection.State.ClientGuid;
        if (guid == null)
        {
            Repeated.Write(LogLevel.Info, "unknown client", "Removed Disconnected Unknown Client");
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
            MsgType = MessageType.SERVER_SETTINGS, ServerSettings = presets.WithPresets(settings.Current)
        });
    }

    /// <summary>
    ///     A gateway hears every side and speaks for others, so not everybody may be one: those on this computer, those
    ///     the settings name, or all if the settings say so.
    /// </summary>
    private bool MayBeGateway(IClientConnection connection)
    {
        var current = settings.Current;
        if (current.GatewaysAllowed || connection.IsLocal) return true;

        var addresses = _gatewayAddresses;
        if (addresses.Item1 != current.GatewayAddresses)
            _gatewayAddresses = addresses = new(current.GatewayAddresses, new AddressList(current.GatewayAddresses));
        if (connection.Address is not { } address) return false;
        if (addresses.Item2.Contains(address)) return true;

        Repeated.Warn("gateway " + address, $"Ignoring a gateway from {address}. To allow it, close the server, add the address to " +
                                            "GATEWAY_ALLOWED_IPS in server.cfg and start the server again");
        return false;
    }

    // ---- joining ----

    /// <summary>
    ///     Whether the message is about the client this connection joined as, joining it first if it's new.
    /// </summary>
    private bool SpeaksForItself(IClientConnection connection, NetworkMessage message)
    {
        var client = message.Client;
        if (!ClientLimits.HasUsableGuid(client)) return false; // a PING, or junk

        var state = connection.State;
        if (state.ClientGuid != null) return state.ClientGuid == client.ClientGuid && clients.ContainsKey(client.ClientGuid);

        if (!HasSupportedVersion(connection, message.Version)) return false;

        // metadata updates carry no radios, so use the ones from the SYNC if we were waiting to join
        client.RadioInfo ??= state.PendingClient?.RadioInfo ?? new PlayerRadioData();
        if (TryJoin(connection, client) || TryReplaceOldConnection(connection, client)) return true;

        // Someone at another address has this GUID: this is an impostor, or a client whose IP changed. Answer a SYNC so a
        // real client can carry on, but don't let it change or announce anything until the old connection has gone.
        if (message.MsgType == MessageType.SYNC)
        {
            state.PendingClient = client;
            if (state.Lists.Take()) SendEverything(connection);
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

    private static bool HasSupportedVersion(IClientConnection connection, string? version)
    {
        if (!Version.TryParse(version, out var parsed))
        {
            Repeated.Warn("unversioned", $"Disconnecting Unversioned Client - {connection.Address}");
            connection.Disconnect();
            return false;
        }

        if (parsed >= OldestVersion) return true;

        Repeated.Warn("old version", $"Disconnecting Unsupported Client Version - Version {parsed} IP {connection.Address}");
        connection.SendAndDisconnect(new NetworkMessage { MsgType = MessageType.VERSION_MISMATCH }.Encode());
        return false;
    }

    private bool TryJoin(IClientConnection connection, ClientData client)
    {
        if (!clients.TryAdd(client.ClientGuid, new ServerClient(client, connection.Id, connection.Address)))
            return false;

        connection.State.ClientGuid = client.ClientGuid;
        connection.State.PendingClient = null;

        // closed by another thread just now, which didn't know yet that there was a client to remove
        Interlocked.MemoryBarrier();
        if (!connection.IsOpen)
        {
            HandleDisconnect(connection);
            return false;
        }

        events.RaiseChanged();
        return true;
    }

    /// <summary>
    ///     From the same IP it's the client reconnecting before the server noticed its old connection die (GUIDs are new on
    ///     every launch), so it takes over. This has to happen now: the DIS gateway registers each of its clients only
    ///     once, right after connecting.
    /// </summary>
    private bool TryReplaceOldConnection(IClientConnection connection, ClientData client)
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

    private void UpdateMetadata(IClientConnection connection, ClientData update)
    {
        if (!clients.TryGetValue(update.ClientGuid, out var client)) return;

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

    private void UpdateRadios(IClientConnection connection, ClientData update)
    {
        if (!clients.TryGetValue(update.ClientGuid, out var client)) return;

        var changed = !client.MetaDataEquals(update, true) || !Equals(client.RadioInfo, update.RadioInfo);
        client.CopyMetadataFrom(update);
        client.RadioInfo = update.RadioInfo ?? new PlayerRadioData();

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

    private void StartExternalAWACS(IClientConnection connection, ClientData client, string? password)
    {
        var coalition = MayTryPassword(connection) ? CoalitionFor(password) : 0;
        if (coalition == 0 && !string.IsNullOrWhiteSpace(password)) CountWrongPassword(connection);
        connection.State.ExternalAWACSCoalition = coalition;
        if (clients.TryGetValue(client.ClientGuid, out var known))
        {
            known.Coalition = coalition;
            known.Name = client.Name;
            events.RaiseChanged();
        }

        connection.Send(new NetworkMessage
        {
            MsgType = MessageType.EXTERNAL_AWACS_MODE_PASSWORD, Client = new ClientData { Coalition = coalition }
        }.Encode());

        client.Coalition = coalition;
        Announce(MessageType.UPDATE, client, null);
    }

    // A program could try them all. Somebody who gave too many wrong ones is told that a right one is wrong as well
    private bool MayTryPassword(IClientConnection connection)
    {
        lock (_wrongPasswords)
        {
            if (MonotonicClock.Ticks - _wrongPasswordsSince > TimeSpan.TicksPerMinute)
            {
                _wrongPasswords.Clear();
                _wrongPasswordsSince = MonotonicClock.Ticks;
            }

            return connection.Address is not { } address ||
                   _wrongPasswords.GetValueOrDefault(address) < ClientLimits.WrongPasswords;
        }
    }

    private void CountWrongPassword(IClientConnection connection)
    {
        if (connection.Address is not { } address || !settings.Current.ExternalAWACSMode) return;

        lock (_wrongPasswords)
        {
            var count = _wrongPasswords[address] = _wrongPasswords.GetValueOrDefault(address) + 1;
            if (count == ClientLimits.WrongPasswords)
                Logger.Warn($"{count} wrong External AWACS Mode passwords from {address}: it has to wait up to a minute");
        }
    }

    /// <summary>0 when the password is wrong or the mode is off.</summary>
    private int CoalitionFor(string? password)
    {
        var current = settings.Current;
        if (!current.ExternalAWACSMode || string.IsNullOrWhiteSpace(password)) return 0;
        if (current.ExternalAWACSBluePassword == password) return 2;
        return current.ExternalAWACSRedPassword == password ? 1 : 0;
    }

    private void EndExternalAWACS(IClientConnection connection, ClientData client)
    {
        if (!clients.TryGetValue(client.ClientGuid, out var known)) return;

        known.Coalition = 0;
        known.Name = "";
        events.RaiseChanged();

        Announce(MessageType.RADIO_UPDATE, client, new PlayerRadioData(), connection.Id);
    }

    // ---- those a gateway speaks for ----

    private void UpdateGatewayClient(IClientConnection connection, ClientData update, bool full)
    {
        if (!ClientLimits.HasUsableGuid(update)) return;

        var guid = update.ClientGuid;
        if (!clients.TryGetValue(guid, out var client))
        {
            if (connection.State.GatewayClients.Count >= ClientLimits.GatewayClients)
            {
                Logger.Debug($"Ignoring a new client of {connection.State.ClientGuid}, which has too many");
                return;
            }

            client = new ServerClient(update, Guid.Empty, connection.Address);
            if (!clients.TryAdd(guid, client)) return; // someone else took the GUID just now

            connection.State.GatewayClients[guid] = true;

            // closed by another thread just now, so nobody else would remove it
            Interlocked.MemoryBarrier();
            if (!connection.IsOpen)
            {
                clients.TryRemove(guid, out _);
                return;
            }
        }
        else if (!connection.State.GatewayClients.ContainsKey(guid))
        {
            // a real player, or another gateway's client
            Logger.Debug($"Ignoring gateway update for {guid} - not created by {connection.State.ClientGuid}");
            return;
        }

        if (!full && client.MetaDataEquals(update, true)) return;

        client.CopyMetadataFrom(update);
        if (full) client.RadioInfo = update.RadioInfo ?? client.RadioInfo;

        Announce(full ? MessageType.RADIO_UPDATE : MessageType.UPDATE, client, full ? client.RadioInfo : null);
        events.RaiseChanged();
    }

    private void RemoveGatewayClient(IClientConnection connection, ClientData client)
    {
        if (!ClientLimits.HasUsableGuid(client)) return;

        var guid = client.ClientGuid;
        if (!connection.State.GatewayClients.TryRemove(guid, out _))
        {
            Logger.Debug($"Ignoring gateway disconnect for {guid} - not created by {connection.State.ClientGuid}");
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
        lock (_order)
        {
            connection.Send(new NetworkMessage
            {
                MsgType = MessageType.SYNC,
                Clients = clients.Values.ToList<ClientData>(),
                ServerSettings = presets.WithPresets(settings.Current)
            }.Encode());
        }
    }

    private void Announce(MessageType type, ClientData client, PlayerRadioData? radios, Guid? except = null)
    {
        var copy = new ClientData { ClientGuid = client.ClientGuid, Gateway = client.Gateway, RadioInfo = radios };
        copy.CopyMetadataFrom(client);
        SendToAll(new NetworkMessage { MsgType = type, Client = copy }, except);
    }

    private void SayGoodbye(ClientData client, Guid? except = null)
    {
        SendToAll(new NetworkMessage { MsgType = MessageType.CLIENT_DISCONNECT, Client = client }, except);
    }

    private void SendToAll(NetworkMessage message, Guid? except = null)
    {
        lock (_order)
        {
            connections.SendToAll(message.Encode(), except);
        }
    }
}
