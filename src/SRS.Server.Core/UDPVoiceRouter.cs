using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Server.Core.TransmissionLogging;
using SRS.Settings;

namespace SRS.Server.Core;

internal class UDPVoiceRouter
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly List<int>
        _emptyBlockedRadios =
            new(); // Used in radio reachability check below, server does not track blocked radios, so forward all

    private readonly ConcurrentDictionary<string, ServerClient> _clientsList;

    // Client GUIDs and IPs already logged for sending voice from the wrong address
    private readonly ConcurrentDictionary<(string guid, IPAddress address), byte> _reportedMismatches = new();

    private const int ReceiveBufferBytes = 2 * 1024 * 1024;

    // Pings from GUIDs the TCP side doesn't know yet, by GUID and IP
    private const int MaxEarlyPings = 1000;
    private static readonly long EarlyPingLifetime = TimeSpan.FromSeconds(15).Ticks; // then the client sends the next one
    private long _earlyPingsCleared;
    private readonly ConcurrentDictionary<(string guid, IPAddress address), (IPEndPoint From, long At)> _earlyPings = new();

    private readonly CancellationTokenSource _stopCancellationToken = new();
    private UdpClient? _listener;

    private readonly ISettingsStore<ServerSettings> _serverSettings;
    private List<double> _globalFrequencies = new();
    //private List<double> _recordingFrequencies = new();
    // private AudioRecordingManager _recordingManager;
    private List<double> _testFrequencies = new();

    private TransmissionLoggingQueue? _transmissionLoggingQueue;

    public UDPVoiceRouter(ConcurrentDictionary<string, ServerClient> clientsList,
        ISettingsStore<ServerSettings> serverSettings)
    {
        _clientsList = clientsList;
        _serverSettings = serverSettings;
        _serverSettings.Changed += OnSettingsChanged;

        UpdateFrequencies(_serverSettings.Current);

        if (_serverSettings.Current.VoiceFromOtherAddressesAllowed)
            Logger.Warn("ALLOW_VOICE_FROM_OTHER_IPS is on: players' voice can be redirected or impersonated");
    }

    private void OnSettingsChanged(ServerSettings old, ServerSettings settings)
    {
        if (old.TestFrequencies != settings.TestFrequencies ||
            old.GlobalLobbyFrequencies != settings.GlobalLobbyFrequencies)
            UpdateFrequencies(settings);
    }

    private void UpdateFrequencies(ServerSettings settings)
    {
        _testFrequencies = ServerRules.ParseFrequencies(settings.TestFrequencies);
        _globalFrequencies = ServerRules.ParseFrequencies(settings.GlobalLobbyFrequencies);
        Logger.Info($"Test frequencies: {string.Join(", ", _testFrequencies)} Hz, " +
                    $"global frequencies: {string.Join(", ", _globalFrequencies)} Hz");
    }

    /// <summary>Opens the voice port and starts routing. Throws if the port can't be used.</summary>
    public void Listen()
    {
        Logger.Info("UDP Voice Router starting...");
        var listener = _listener = new UdpClient();

        //TODO check this
        if (OperatingSystem.IsWindows())
        {
            try
            {
                listener.AllowNatTraversal(true);
            }
            catch
            {
                // ignored
            }

            try
            {
                // SIO_UDP_CONNRESET: without this, every packet to a player whose program is gone ends a receive with an error
                listener.Client.IOControl(unchecked((int)0x9800000C), [0, 0, 0, 0], null);
            }
            catch
            {
                // ignored: it only keeps the log clean
            }
        }
        
        try
        {
            // the default of 64 KB is full after a few hundred packets, and what comes then is lost. Linux may give less
            listener.Client.ReceiveBufferSize = ReceiveBufferBytes;
        }
        catch (SocketException)
        {
            // then with the default
        }

        listener.ExclusiveAddressUse = true;
        listener.DontFragment = true;

        var settings = _serverSettings.Current;
        if (!IPAddress.TryParse(settings.BindAddress, out var address)) address = IPAddress.Any;
        listener.Client.Bind(new IPEndPoint(address, settings.Port));

        _transmissionLoggingQueue = new TransmissionLoggingQueue(_serverSettings);
        _transmissionLoggingQueue.Start();

        Task.Run(() => ProcessIncomingPacketsAsync(listener));
    }

    public void RequestStop()
    {
        _serverSettings.Changed -= OnSettingsChanged;
        _stopCancellationToken.Cancel();
        _listener?.Dispose(); // frees the port before this returns
        _transmissionLoggingQueue?.Stop();
        _transmissionLoggingQueue = null;
    }

    private async Task SendAsync(UdpClient listener, OutgoingUDPPackets voice)
    {
        foreach (var recipient in voice.OutgoingEndPoints)
            try
            {
                // one after the other: it only hands the packet to the system, so there is nothing to wait for
                await listener.SendAsync(voice.ReceivedPacket, recipient, _stopCancellationToken.Token);
            }
            catch (Exception)
            {
                // Deliberately ignored, can be spammy. The others still get it
            }
    }

    private async Task ProcessIncomingPacketsAsync(UdpClient listener)
    {
        while (!_stopCancellationToken.IsCancellationRequested)
        {
            try
            {
                var inbound = await listener.ReceiveAsync(_stopCancellationToken.Token);
                var rawBytes = inbound.Buffer;
                var receivedFromEP = inbound.RemoteEndPoint;
                if (rawBytes?.Length == 22)
                {
                    try
                    {
                        //lookup guid here
                        //22 bytes are guid!
                        var guid = Encoding.ASCII.GetString(
                            rawBytes, 0, 22);

                        if (_clientsList.TryGetValue(guid, out var client))
                        {
                            // no reply either, so a real client caught by this shows voice as disconnected
                            if (!IsFromClient(client, receivedFromEP)) continue;

                            client.VoipPort = receivedFromEP;
                        }
                        else
                        {
                            RememberEarlyPing(guid, receivedFromEP);
                        }

                        //send back ping UDP, don't care much about the result.
                        var pong = Task.Run(async () => await listener.SendAsync(rawBytes, rawBytes.Length, receivedFromEP), _stopCancellationToken.Token);
                       
                    }
                    catch (Exception e)
                    {
                        Logger.Error(e, "Bad send?");
                    }
                }
                else if (rawBytes?.Length is > 22 and <= ClientLimits.VoiceBytes)
                {
                    var forwarded = Task.Run(() => ProcessPendingPacketAsync(listener, new PendingPacket
                    {
                        RawBytes = rawBytes,
                        ReceivedFrom = receivedFromEP
                    }), _stopCancellationToken.Token);
                }
            }
            catch (OperationCanceledException)
            {
                // Normal termination, let the top while loop catch it.
            }
            catch (Exception) when (_stopCancellationToken.IsCancellationRequested)
            {
                // the socket was closed under it
            }
            catch (Exception e)
            {
                Logger.Error(e, "Error in UDP Voice Router listener");
            }
        }

        Logger.Info("UDP Voice Router Listener stopped.");
    }

    /// <summary>
    ///     A joining client starts voice right after sending its TCP sync, so its first ping can get here before the
    ///     sync has been processed. The next ping is 15 seconds later, and until then it would hear nobody.
    /// </summary>
    private void RememberEarlyPing(string guid, IPEndPoint from)
    {
        var now = MonotonicClock.Ticks;
        if (_earlyPings.Count >= MaxEarlyPings)
        {
            // not for every packet: this thread also receives all voice
            if (now - _earlyPingsCleared < TimeSpan.TicksPerSecond) return;
            _earlyPingsCleared = now;

            foreach (var ping in _earlyPings)
                if (now - ping.Value.At > EarlyPingLifetime)
                    _earlyPings.TryRemove(ping);

            if (_earlyPings.Count >= MaxEarlyPings) return;
        }

        _earlyPings[(guid, from.Address)] = (from, now);
    }

    private IPEndPoint? UseEarlyPing(ServerClient client)
    {
        if (_earlyPings.IsEmpty || client.SessionAddress == null
                                || !_earlyPings.TryRemove((client.ClientGuid, client.SessionAddress), out var ping)
                                || MonotonicClock.Ticks - ping.At > EarlyPingLifetime)
            return null;

        client.VoipPort = ping.From;
        return ping.From;
    }

    /// <summary>
    ///     GUIDs are public, so a GUID alone doesn't prove who sent a packet: it must also come from the same IP as
    ///     the client's TCP connection. Gateways send voice for all their clients from their own IP.
    /// </summary>
    private bool IsFromClient(ServerClient client, IPEndPoint from)
    {
        if (from.Address.Equals(client.SessionAddress)) return true;

        if (_serverSettings.Current.VoiceFromOtherAddressesAllowed) return true;

        // once per client and address, so forged traffic can't flood the log
        if (_reportedMismatches.Count < 1000 && _reportedMismatches.TryAdd((client.ClientGuid, from.Address), 0))
            Logger.Warn($"Ignoring voice for {client.Name} ({client.ClientGuid}) from {from.Address}: " +
                        $"their connection is from {client.SessionAddress}. If this is a real player, " +
                        "ALLOW_VOICE_FROM_OTHER_IPS in server.cfg turns this check off");
        return false;
    }

    private async Task ProcessPendingPacketAsync(UdpClient listener, PendingPacket udpPacket)
    {
        try
        {
            //last 22 bytes are guid!
            var guid = Encoding.ASCII.GetString(
                udpPacket.RawBytes, udpPacket.RawBytes.Length - 22, 22);

            if (_clientsList.TryGetValue(guid, out var client) && IsFromClient(client, udpPacket.ReceivedFrom)
                                                              && client.Voice.Take())
            {
                if(!client.GatewayClient)
                    client.VoipPort = udpPacket.ReceivedFrom;

                var spectatorAudioDisabled =
                    _serverSettings.Current.SpectatorsAudioDisabled;

                if ((client.Coalition == 0 && spectatorAudioDisabled) || client.Muted)
                {
                    // IGNORE THE AUDIO
                }
                else
                {
                    //decode
                    var udpVoicePacket = UDPVoicePacket.DecodeVoicePacket(udpPacket.RawBytes);

                    if (udpVoicePacket?.Frequencies.Length <= ClientLimits.VoiceFrequencies)
                    //magical ping ignore message 4 - its an empty voip packet to initialise VoIP if
                    //someone doesnt transmit
                    {
                        var outgoingVoice = GenerateOutgoingPacket(udpVoicePacket, udpPacket, client.ClientGuid, client.Coalition);

                        if (outgoingVoice != null)
                        {
                            //Add to the processing queue
                            await SendAsync(listener, outgoingVoice);

                            //mark as transmitting for the UI
                            var mainFrequency = udpVoicePacket.Frequencies.FirstOrDefault();
                            // Only trigger transmitting frequency update for "proper" packets (excluding invalid frequencies and magic ping packets with modulation 4)
                            if (mainFrequency > 0)
                            {
                                var mainModulation = (Modulation)udpVoicePacket.Modulations[0];
                                if (mainModulation == Modulation.INTERCOM)
                                    client.TransmittingFrequency = "INTERCOM";
                                else
                                    client.TransmittingFrequency =
                                        $"{(mainFrequency / 1000000).ToString("0.000", CultureInfo.InvariantCulture)} {mainModulation}";
                                client.LastTransmissionReceived = DateTime.Now;

                                // Only log the initial transmission
                                // only log received transmissions!
                                if (udpVoicePacket.RetransmissionCount == 0)
                                    _transmissionLoggingQueue?.LogTransmission(client);
                            }
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected termination.
        }
        catch (Exception)
        {
            //Hide for now, slows down too much....
        }
    }

    /// <summary>Everybody hears these, whatever their side and radios.</summary>
    private bool IsOnLobbyFrequency(UDPVoicePacket voice)
    {
        foreach (var frequency in voice.Frequencies)
        foreach (var lobby in _globalFrequencies)
            if (RadioData.FreqCloseEnough(lobby, frequency))
                return true;

        return false;
    }

    private OutgoingUDPPackets? GenerateOutgoingPacket(UDPVoicePacket udpVoice, PendingPacket pendingPacket,
        string sendingClientGuid, int sendingClientCoalition)
    {
        var nodeHopCount =
            _serverSettings.Current.RetransmissionNodeLimit;

        if (udpVoice.RetransmissionCount > nodeHopCount)
            //not allowed to retransmit any further
            return null;

        var outgoingList = new HashSet<IPEndPoint>();

        var coalitionSecurity =
            _serverSettings.Current.CoalitionAudioSecurity;

        var strictEncryption = _serverSettings.Current.StrictRadioEncryption;

        var global = IsOnLobbyFrequency(udpVoice);

        foreach (var client in _clientsList)
            if (!client.Key.Equals(sendingClientGuid))
            {
                if (client.Value.GatewayClient) continue;

                var ip = client.Value.VoipPort ?? UseEarlyPing(client.Value);
                if (ip == null) continue;

                if (global || client.Value.Gateway)
                {
                    outgoingList.Add(ip);
                }
                // check that either coalition radio security is disabled OR the coalitions match
                else if (!coalitionSecurity || client.Value.Coalition == sendingClientCoalition)
                {
                    var radioInfo = client.Value.RadioInfo;

                    if (radioInfo != null)
                        for (var i = 0; i < udpVoice.Frequencies.Length; i++)
                        {
                            var receivingRadio = radioInfo.CanHearTransmission(udpVoice.Frequencies[i],
                                (Modulation)udpVoice.Modulations[i],
                                udpVoice.Encryptions[i],
                                strictEncryption,
                                udpVoice.UnitId,
                                _emptyBlockedRadios,
                                out _,
                                out _);

                            //only send if we can hear!
                            if (receivingRadio != null) outgoingList.Add(ip);
                        }
                }
            }
            else
            {
                var ip = client.Value.VoipPort;

                if (ip == null) continue;

                foreach (var frequency in udpVoice.Frequencies)
                foreach (var testFrequency in _testFrequencies)
                    if (RadioData.FreqCloseEnough(testFrequency, frequency))
                    {
                        //send back to sending client as its a test frequency
                        outgoingList.Add(ip);
                        break;
                    }
            }

        if (outgoingList.Count > 0)
            return new OutgoingUDPPackets
            {
                OutgoingEndPoints = outgoingList,
                ReceivedPacket = pendingPacket.RawBytes
            };

        return null;
    }
}