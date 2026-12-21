using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using NLog;
using LogManager = NLog.LogManager;
using OpusApplication = Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Application;

namespace Ciribob.DCS.SimpleRadio.Standalone.Gateway;

/// <summary>
/// Relays DCS voice-chat radio transmissions into SRS.
///
/// It connects to SRS as one client with the Gateway flag, and registers a gateway client
/// (a "dummy") for every DCS player who is in a unit, keyed by object id (SRS unitId) and seat.
/// While a player's aircraft is transmitting (game radio start..finish) and their voice chat is in
/// RADIO mode, their decoded voice is Opus-encoded and sent as UDP voice under the dummy's GUID,
/// tagged with the keyed radios' frequencies, modulations and the transmission's crypto key.
/// Intercom, hot mic and room voice never start a game radio transmission, so they are never relayed.
/// A dummy is withdrawn while a real SRS client is in the same unit and seat, so nobody is heard twice.
///
/// DCS server performance: the On* methods are called on DCS's own threads (voice, audio and simulation).
/// They only copy their data into a bounded queue and return; they never block, lock, allocate much or
/// touch the network. One background worker thread, below normal priority, owns all the state, does the
/// Opus encoding and drives the SRS connection. If the worker falls behind, the queue drops the newest
/// items rather than growing, and audio for players who are not transmitting is not even queued.
///
/// SRS connection: if the server is unreachable or drops, the gateway keeps DCS state, retries with
/// backoff (2 s doubling to 60 s), and re-registers every dummy once it is back. Nothing is relayed meanwhile.
/// </summary>
public sealed class SRSGateway
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private const int SampleRate = 48000; // what the DCS tap delivers
    private const int FrameMs = 40; // SRS sends 40 ms Opus frames
    private const int VoiceChatRadioMode = 1;
    private const int QueueCapacity = 4096; // ~8 s of audio for 5 talkers, plus state
    private static readonly TimeSpan SyncInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MinBackoff = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan AircraftExpiry = TimeSpan.FromMinutes(10);

    private readonly GatewayConfig _config;
    private readonly Channel<GatewayEvent> _queue;
    private readonly Thread _worker;
    private readonly CancellationTokenSource _stop = new();
    private long _dropped;

    // peers whose audio the worker wants right now; replaced (never mutated) by the worker, read by DCS threads
    private volatile HashSet<int> _audioWanted = new();

    // ---- worker-thread state (only touched by the worker) ----
    private readonly Dictionary<int, DCSPeer> _peers = new();
    private readonly Dictionary<uint, DCSAircraft> _aircraft = new();
    private readonly Dictionary<int, PeerEncoder> _encoders = new();
    private readonly Dictionary<int, SRClientBase> _registered = new(); // dummies SRS knows, by peer id
    private readonly Dictionary<int, DateTime> _registeredAt = new(); // when each dummy was first registered (UTC)
    private readonly ManualResetEventSlim _srsClosed = new(true); // set once the SRS TCP connection has fully closed
    private readonly Dictionary<int, string> _aircraftTypes = new(); // aircraft type per mission slot unit id

    // SRS clients need a moment to receive a new client's radio info before they will play its audio
    private static readonly TimeSpan RegistrationSettle = TimeSpan.FromSeconds(1);
    private readonly string _gatewayGuid = ShortGuid.NewGuid();
    private readonly StatusListener _statusListener;
    private ConnectionState _state = ConnectionState.Disconnected;
    private DateTime _nextAttempt = DateTime.MinValue;
    private DateTime _connectStarted;
    private TimeSpan _backoff = MinBackoff;
    private TCPClientHandler? _tcp;
    private UDPVoiceHandler? _udp;
    private IPEndPoint? _endpoint;
    private DateTime _nextSync = DateTime.MinValue;
    private long _reportedDrops;
    private readonly Dictionary<string, int> _echoes = new(); // our own dummies' packets the server sent back, by GUID

    private enum ConnectionState
    {
        Disconnected,
        Connecting,
        Connected
    }

    public SRSGateway(GatewayConfig config)
    {
        _config = config;
        if (!config.WithdrawForRealSRSClients)
            Logger.Warn(
                "WithdrawForRealSRSClients is off: DCS players are relayed even when they also run SRS (testing only)");
        _queue = Channel.CreateBounded<GatewayEvent>(
            new BoundedChannelOptions(QueueCapacity)
            {
                FullMode = BoundedChannelFullMode.DropWrite,
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false
            },
            dropped =>
            {
                Interlocked.Increment(ref _dropped);
                dropped.ReturnBuffer();
            });
        _statusListener = new StatusListener(this);
        _worker = new Thread(WorkerLoop)
        {
            Name = "SRS Gateway",
            IsBackground = true, // never keeps DCS alive at shutdown
            Priority = ThreadPriority.BelowNormal
        };
    }

    /// <summary>Returns immediately: the worker connects in the background.</summary>
    public void Start()
    {
        EventBus.Instance.SubscribeOnBackgroundThread(_statusListener);
        _worker.Start();
    }

    public void Stop()
    {
        _stop.Cancel();
        _queue.Writer.TryComplete();
        if (!_worker.Join(TimeSpan.FromSeconds(3))) Logger.Warn("Gateway worker did not stop in time");
        // the worker asked the SRS connection to close; wait for it so the server drops our gateway client and
        // its dummies straight away (DCS may unload us right after this) rather than when its connection times out
        if (!_srsClosed.Wait(TimeSpan.FromSeconds(2))) Logger.Warn("SRS connection did not close in time");
        EventBus.Instance.Unsubscribe(_statusListener);
    }

    // ---------------------------------------------------------------- DCS threads: enqueue only

    public void OnVoiceChatMessage(string json) =>
        Enqueue(new GatewayEvent(EventKind.VoiceChat) { Json = json });

    public void OnPeerClosed(int peerId) =>
        Enqueue(new GatewayEvent(EventKind.PeerClosed) { PeerId = peerId });

    public void OnRadioState(uint objectId, int radioIndex, bool on, double frequency, int modulation) =>
        Enqueue(new GatewayEvent(EventKind.RadioState)
        {
            ObjectId = objectId, RadioIndex = radioIndex, On = on, Frequency = frequency, Modulation = modulation
        });

    public void OnTransmitStart(uint objectId, int cryptoKey, uint keyedRadios) =>
        Enqueue(new GatewayEvent(EventKind.TransmitStart)
            { ObjectId = objectId, CryptoKey = cryptoKey, KeyedRadios = keyedRadios });

    public void OnTransmitFinish(uint objectId) =>
        Enqueue(new GatewayEvent(EventKind.TransmitFinish) { ObjectId = objectId });

    /// <summary>Decoded voice from one DCS peer (16-bit mono 48 kHz, 10 ms per call).</summary>
    public void OnPeerAudio(int peerId, ReadOnlySpan<short> pcm, int sampleRate)
    {
        // cheap early-out: nearly all audio is from players who are not on the radio
        if (sampleRate != SampleRate || !_audioWanted.Contains(peerId)) return;

        var buffer = ArrayPool<short>.Shared.Rent(pcm.Length);
        pcm.CopyTo(buffer);
        Enqueue(new GatewayEvent(EventKind.Audio) { PeerId = peerId, Pcm = buffer, PcmLength = pcm.Length });
    }

    private void Enqueue(GatewayEvent e)
    {
        if (!_queue.Writer.TryWrite(e)) e.ReturnBuffer(); // completed (stopping)
    }

    // ---------------------------------------------------------------- worker thread

    private void WorkerLoop()
    {
        Logger.Info("Gateway worker started");
        var reader = _queue.Reader;
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                // handle everything queued, then housekeeping at most every SyncInterval
                while (reader.TryRead(out var e))
                {
                    Handle(e);
                    if (DateTime.UtcNow >= _nextSync) break;
                }

                var now = DateTime.UtcNow;
                if (now >= _nextSync)
                {
                    _nextSync = now + SyncInterval;
                    Housekeeping(now);
                }

                DrainReturnedAudio();
                WaitForWork(reader, 100);
            }
            catch (Exception ex)
            {
                // never let the worker die: log and carry on
                Logger.Error(ex, "Gateway worker error");
                Thread.Sleep(100);
            }
        }

        DisconnectFromSRS();
        Logger.Info("Gateway worker stopped");
    }

    private void WaitForWork(ChannelReader<GatewayEvent> reader, int timeoutMs)
    {
        try
        {
            var wait = reader.WaitToReadAsync(_stop.Token).AsTask();
            wait.Wait(timeoutMs);
        }
        catch (Exception)
        {
            // cancelled or completed: the loop condition handles it
        }
    }

    private void Handle(GatewayEvent e)
    {
        switch (e.Kind)
        {
            case EventKind.VoiceChat:
                try
                {
                    VoiceChatMessages.Apply(e.Json!, PeerFor, _aircraftTypes, _peers.Values);
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex, "Could not parse VoiceChat message");
                }

                UpdateAudioWanted();
                break;

            case EventKind.PeerClosed:
                _peers.Remove(e.PeerId);
                if (_encoders.Remove(e.PeerId, out var encoder)) encoder.Dispose();
                if (_registered.Remove(e.PeerId, out var dummy) && _state == ConnectionState.Connected)
                    Unregister(dummy);
                UpdateAudioWanted();
                break;

            case EventKind.RadioState:
                if (e.RadioIndex < 0 || e.RadioIndex >= DCSAircraft.MaxRadios) break;
                var aircraft = AircraftFor(e.ObjectId);
                ref var radio = ref aircraft.Radios[e.RadioIndex];
                radio.On = e.On;
                radio.Frequency = e.Frequency;
                radio.Modulation = e.Modulation;
                break;

            case EventKind.TransmitStart:
                var tx = AircraftFor(e.ObjectId);
                tx.Transmitting = true;
                tx.CryptoKey = e.CryptoKey;
                tx.KeyedRadios = e.KeyedRadios;
                UpdateAudioWanted();
                break;

            case EventKind.TransmitFinish:
                AircraftFor(e.ObjectId).Transmitting = false;
                UpdateAudioWanted();
                break;

            case EventKind.Audio:
                try
                {
                    RelayAudio(e.PeerId, e.Pcm.AsSpan(0, e.PcmLength));
                }
                finally
                {
                    e.ReturnBuffer();
                }

                break;

            case EventKind.SRSConnected:
                if (_state == ConnectionState.Connecting)
                {
                    Logger.Info($"Connected to SRS at {_endpoint}");
                    _state = ConnectionState.Connected;
                    _backoff = MinBackoff;
                    _udp = new UDPVoiceHandler(_gatewayGuid, _endpoint!);
                    _udp.Connect();
                    _registered.Clear(); // register every dummy afresh
                    _nextSync = DateTime.MinValue;
                }

                break;

            case EventKind.SRSDisconnected:
                if (_state != ConnectionState.Disconnected) OnSRSLost("connection closed");
                break;
        }
    }

    private void Housekeeping(DateTime now)
    {
        switch (_state)
        {
            case ConnectionState.Disconnected when now >= _nextAttempt:
                StartConnect(now);
                break;
            case ConnectionState.Connecting when now - _connectStarted > ConnectTimeout:
                OnSRSLost("connect timed out");
                break;
            case ConnectionState.Connected:
                SyncDummies();
                UpdateAudioWanted(); // also closes relays whose tail has run out
                break;
        }

        // forget aircraft nobody is in that have not reported for a while (destroyed / despawned)
        foreach (var id in _aircraft.Where(a => now - a.Value.LastUpdate > AircraftExpiry &&
                                                _peers.Values.All(p => p.ObjectId != a.Key))
                     .Select(a => a.Key).ToList())
            _aircraft.Remove(id);

        foreach (var (guid, count) in _echoes)
        {
            var name = _peers.Values.FirstOrDefault(p => p.SRSGuid == guid)?.Name ?? guid;
            Logger.Info($"SRS server forwarded {count} packets from {name}");
        }

        _echoes.Clear();

        var dropped = Interlocked.Read(ref _dropped);
        if (dropped != _reportedDrops)
        {
            Logger.Warn($"Gateway queue full: dropped {dropped - _reportedDrops} events");
            _reportedDrops = dropped;
        }
    }

    /// <summary>
    /// As a Gateway connection, SRS sends us every voice packet on the server. We don't play any of it,
    /// but it has to be taken out of the UDP handler's queue or it grows without limit. Packets from our own
    /// dummies are counted, which shows what the server actually forwarded.
    /// </summary>
    // debug: SRS_GATEWAY_DUMP=1 logs every voice packet the server sends us (timing and header fields)
    private static readonly bool DumpPackets = Environment.GetEnvironmentVariable("SRS_GATEWAY_DUMP") == "1";

    private readonly Stopwatch _dumpClock = Stopwatch.StartNew();

    private void DumpPacket(byte[] bytes, string guid)
    {
        var p = UDPVoicePacket.DecodeVoicePacket(bytes);
        if (p == null) return;
        Logger.Info(
            $"DUMP t={_dumpClock.ElapsedMilliseconds} guid={guid} orig={p.OriginalClientGuid} pkt={p.PacketNumber} " +
            $"len={p.AudioPart1Length} f={string.Join(",", p.Frequencies)} m={string.Join(",", p.Modulations)} " +
            $"e={string.Join(",", p.Encryptions)} unit={p.UnitId} rtx={p.RetransmissionCount} bytes={bytes.Length}");
    }

    private void DrainReturnedAudio()
    {
        var udp = _udp;
        if (udp == null) return;
        while (udp.EncodedAudio.TryTake(out var bytes))
        {
            if (bytes.Length < 22) continue;
            var guid = Encoding.ASCII.GetString(bytes, bytes.Length - 22, 22);
            if (DumpPackets) DumpPacket(bytes, guid);
            if (_registered.Values.Any(d => d.ClientGuid == guid))
                _echoes[guid] = _echoes.GetValueOrDefault(guid) + 1;
        }
    }

    // ---------------------------------------------------------------- SRS connection

    private void StartConnect(DateTime now)
    {
        _state = ConnectionState.Connecting;
        _connectStarted = now;
        try
        {
            _endpoint = new IPEndPoint(ResolveHost(_config.SRSHost), _config.SRSPort); // re-resolved each attempt
            var self = new SRClientBase
            {
                ClientGuid = _gatewayGuid,
                Name = _config.GatewayName,
                Coalition = 0,
                Gateway = true,
                RadioInfo = new PlayerRadioInfoBase(),
                LatLngPosition = new LatLngPosition()
            };

            Logger.Info($"Connecting to SRS at {_endpoint}");
            _srsClosed.Reset();
            _tcp = new TCPClientHandler(_gatewayGuid, self);
            _tcp.TryConnect(_endpoint); // its own thread; reports back through TCPClientStatusMessage
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not start SRS connection to {_config.SRSHost}:{_config.SRSPort}: {ex.Message}");
            OnSRSLost("connect failed");
        }
    }

    private void OnSRSLost(string reason)
    {
        var wasConnected = _state == ConnectionState.Connected;
        DisconnectFromSRS();
        _state = ConnectionState.Disconnected;
        _registered.Clear(); // the server drops gateway clients with our connection
        foreach (var encoder in _encoders.Values) encoder.Reset();
        UpdateAudioWanted();

        _nextAttempt = DateTime.UtcNow + _backoff;
        if (wasConnected) Logger.Warn($"Lost SRS connection ({reason}) - reconnecting in {_backoff.TotalSeconds:0} s");
        else Logger.Info($"SRS not reachable ({reason}) - retrying in {_backoff.TotalSeconds:0} s");
        _backoff = TimeSpan.FromSeconds(Math.Min(MaxBackoff.TotalSeconds, _backoff.TotalSeconds * 2));
    }

    private void DisconnectFromSRS()
    {
        try
        {
            _udp?.RequestStop();
        }
        catch (Exception)
        {
        }

        _udp = null;
        var tcp = _tcp;
        _tcp = null;
        if (tcp != null) _ = tcp.RequestDisconnectAsync();
    }

    /// <summary>
    /// Brings SRS's gateway clients in line with the DCS players: register or update a dummy for each
    /// player in a unit, and withdraw it if they leave the unit or a real SRS client takes their seat.
    /// </summary>
    private void SyncDummies()
    {
        var ourGuids = _peers.Values.Select(p => p.SRSGuid).ToHashSet();

        // the server echoes our dummies back without the GatewayClient flag, so skip them by GUID
        var realSeats = new HashSet<(uint unitId, int seat)>();
        foreach (var client in ConnectedClientsSingleton.Instance.Values)
        {
            if (client.GatewayClient || client.Gateway || client.RadioInfo == null) continue;
            if (client.ClientGuid == _gatewayGuid || ourGuids.Contains(client.ClientGuid)) continue;
            if (!_config.WithdrawForRealSRSClients) break;
            if (client.RadioInfo.unitId != 0) realSeats.Add((client.RadioInfo.unitId, client.Seat));
        }

        var changed = false;
        foreach (var peer in _peers.Values)
        {
            var wanted = peer.ObjectId != 0 && peer.Side != 0 && !realSeats.Contains((peer.ObjectId, peer.Seat));
            _registered.TryGetValue(peer.PeerId, out var current);

            if (!wanted)
            {
                if (current != null)
                {
                    Logger.Info(realSeats.Contains((peer.ObjectId, peer.Seat))
                        ? $"Real SRS client in unit {peer.ObjectId} seat {peer.Seat}: withdrawing {current.Name}"
                        : $"Withdrawing {current.Name} (left unit)");
                    Unregister(current);
                    _registered.Remove(peer.PeerId);
                    changed = true;
                }

                continue;
            }

            var dummy = BuildDummy(peer);
            if (current == null || !current.MetaDataEquals(dummy, false) || !Equals(current.RadioInfo, dummy.RadioInfo))
            {
                if (current == null) Logger.Info($"Registering {dummy.Name} (unit {peer.ObjectId}, seat {peer.Seat})");
                else
                    Logger.Info($"Updating {dummy.Name}: " +
                                (current.MetaDataEquals(dummy, false) ? "radios changed" : "details changed"));
                _registered[peer.PeerId] = dummy;
                if (current == null) _registeredAt[peer.PeerId] = DateTime.UtcNow;
                _ = EventBus.Instance.PublishOnBackgroundThreadAsync(new GatewayUnitUpdateMessage
                    { FullUpdate = true, UnitUpdate = dummy });
                changed = true;
            }
        }

        if (changed) UpdateAudioWanted();
    }

    private static void Unregister(SRClientBase dummy)
    {
        _ = EventBus.Instance.PublishOnBackgroundThreadAsync(new GatewayUnitDisconnectedMessage { UnitUpdate = dummy });
    }

    private SRClientBase BuildDummy(DCSPeer peer)
    {
        var radioInfo = new PlayerRadioInfoBase
            { unitId = peer.ObjectId, unit = peer.AircraftType.Length > 0 ? peer.AircraftType : "DCS" };
        if (_aircraft.TryGetValue(peer.ObjectId, out var aircraft))
        {
            // SRS radio 0 is intercom; DCS radio n becomes SRS radio n + 1
            for (var i = 0; i < DCSAircraft.MaxRadios && i + 1 < radioInfo.radios.Length; i++)
            {
                var dcs = aircraft.Radios[i];
                if (!dcs.On) continue;
                radioInfo.radios[i + 1].freq = RoundFrequency(dcs.Frequency);
                radioInfo.radios[i + 1].modulation = ToSRSModulation(dcs.Modulation);
            }
        }

        return new SRClientBase
        {
            ClientGuid = peer.SRSGuid,
            Name = _config.DummyNamePrefix + peer.Name,
            Coalition = peer.Side,
            Seat = peer.Seat,
            AllowRecord = false,
            GatewayClient = true,
            RadioInfo = radioInfo,
            LatLngPosition = new LatLngPosition()
        };
    }

    // ---------------------------------------------------------------- audio

    private void RelayAudio(int peerId, ReadOnlySpan<short> pcm)
    {
        if (!_peers.TryGetValue(peerId, out var peer)) return;
        if (!_encoders.TryGetValue(peerId, out var encoder))
        {
            encoder = new PeerEncoder();
            _encoders[peerId] = encoder;
        }

        var transmission = _state == ConnectionState.Connected ? RelayTransmission(peer, encoder) : null;
        if (transmission == null)
        {
            EndRelay(peer, encoder);
            return;
        }

        var opus = encoder.Add(pcm);
        if (opus == null) return;

        if (!encoder.Relaying)
            Logger.Info($"Relaying {peer.Name} (unit {peer.ObjectId}) on " +
                        string.Join(", ", transmission.Value.Frequencies.Select(f => $"{f / 1e6:0.000} MHz")) +
                        $" key {transmission.Value.Encryptions[0]}");
        encoder.Relaying = true;
        encoder.PacketsSent++;

        var guid = Encoding.ASCII.GetBytes(peer.SRSGuid);
        _udp?.Send(new UDPVoicePacket
        {
            AudioPart1Bytes = opus,
            AudioPart1Length = (ushort)opus.Length,
            Frequencies = transmission.Value.Frequencies,
            Modulations = transmission.Value.Modulations,
            Encryptions = transmission.Value.Encryptions,
            UnitId = peer.ObjectId,
            GuidBytes = guid,
            OriginalClientGuidBytes = guid,
            RetransmissionCount = 0,
            PacketNumber =
                encoder.NextPacketNumber++ // per dummy, like a real client: never reset between transmissions
        }, true);
    }

    private static void EndRelay(DCSPeer peer, PeerEncoder encoder)
    {
        if (encoder.Relaying) Logger.Info($"Relay of {peer.Name} ended after {encoder.PacketsSent} packets");
        encoder.Reset();
    }

    /// <summary>Recomputes which peers' audio is worth queuing, and closes relays that ended.</summary>
    private void UpdateAudioWanted()
    {
        var wanted = new HashSet<int>();
        if (_state == ConnectionState.Connected)
            foreach (var peer in _peers.Values)
                if (CurrentTransmission(peer) != null ||
                    RelayTransmission(peer, _encoders.GetValueOrDefault(peer.PeerId)) != null)
                    wanted.Add(peer.PeerId);

        foreach (var (peerId, encoder) in _encoders)
            if (!wanted.Contains(peerId) && encoder.Relaying && _peers.TryGetValue(peerId, out var peer))
                EndRelay(peer, encoder);

        _audioWanted = wanted;
    }

    private readonly record struct Transmission(double[] Frequencies, byte[] Modulations, byte[] Encryptions);

    // DCS reports the end of a transmission ~100 ms before the last of its audio arrives through WebRTC:
    // keep relaying on the same radios for this long so the final words are not clipped
    private static readonly TimeSpan TransmissionTail = TimeSpan.FromMilliseconds(300);

    /// <summary>CurrentTransmission, extended by <see cref="TransmissionTail"/> after it ends.</summary>
    private Transmission? RelayTransmission(DCSPeer peer, PeerEncoder? encoder)
    {
        var now = DateTime.UtcNow;
        var current = CurrentTransmission(peer, requireSettled: true);
        if (encoder == null) return current;
        if (current != null)
        {
            encoder.LastTransmission = current;
            encoder.TailUntil = now + TransmissionTail;
            return current;
        }

        return encoder.Relaying && now < encoder.TailUntil && _registered.ContainsKey(peer.PeerId)
            ? encoder.LastTransmission
            : null;
    }

    /// <summary>The radios this peer is transmitting on right now, or null if they are not on the radio.</summary>
    private Transmission? CurrentTransmission(DCSPeer peer, bool requireSettled = false)
    {
        if (peer.VoiceMode != VoiceChatRadioMode || peer.ObjectId == 0) return null;
        if (!_registered.ContainsKey(peer.PeerId)) return null; // no dummy: not relayed (e.g. real SRS client)
        if (requireSettled && DateTime.UtcNow - _registeredAt.GetValueOrDefault(peer.PeerId) < RegistrationSettle)
            return null; // just registered: SRS clients may not know it yet
        if (!_aircraft.TryGetValue(peer.ObjectId, out var aircraft) || !aircraft.Transmitting) return null;

        var freqs = new List<double>();
        var mods = new List<byte>();
        for (var i = 0; i < DCSAircraft.MaxRadios; i++)
        {
            if ((aircraft.KeyedRadios & (1u << i)) == 0) continue;
            var radio = aircraft.Radios[i];
            if (radio.Frequency <= 0) continue;
            freqs.Add(RoundFrequency(radio.Frequency));
            mods.Add((byte)ToSRSModulation(radio.Modulation));
        }

        if (freqs.Count == 0) return null;

        var key = (byte)Math.Clamp(aircraft.CryptoKey, 0, 255);
        return new Transmission(freqs.ToArray(), mods.ToArray(), Enumerable.Repeat(key, freqs.Count).ToArray());
    }

    // ---------------------------------------------------------------- helpers

    private double RoundFrequency(double hz)
    {
        var step = Math.Max(1, _config.FrequencyRoundingHz);
        return Math.Round(hz / step) * step;
    }

    private static Modulation ToSRSModulation(int dcsModulation) =>
        dcsModulation == 1 ? Modulation.FM : Modulation.AM;

    private DCSPeer PeerFor(int peerId)
    {
        if (!_peers.TryGetValue(peerId, out var peer))
        {
            peer = new DCSPeer(peerId);
            _peers[peerId] = peer;
        }

        return peer;
    }

    private DCSAircraft AircraftFor(uint objectId)
    {
        if (!_aircraft.TryGetValue(objectId, out var aircraft))
        {
            aircraft = new DCSAircraft();
            _aircraft[objectId] = aircraft;
        }

        aircraft.LastUpdate = DateTime.UtcNow;
        return aircraft;
    }

    private static IPAddress ResolveHost(string host)
    {
        if (IPAddress.TryParse(host, out var ip)) return ip;
        return Dns.GetHostAddresses(host).First(a => a.AddressFamily == AddressFamily.InterNetwork);
    }

    // ---------------------------------------------------------------- types

    private enum EventKind
    {
        VoiceChat,
        PeerClosed,
        RadioState,
        TransmitStart,
        TransmitFinish,
        Audio,
        SRSConnected,
        SRSDisconnected
    }

    private sealed class GatewayEvent
    {
        public GatewayEvent(EventKind kind)
        {
            Kind = kind;
        }

        public EventKind Kind { get; }
        public string? Json;
        public int PeerId;
        public uint ObjectId;
        public int RadioIndex;
        public bool On;
        public double Frequency;
        public int Modulation;
        public int CryptoKey;
        public uint KeyedRadios;
        public short[]? Pcm;
        public int PcmLength;

        public void ReturnBuffer()
        {
            var pcm = Pcm;
            Pcm = null;
            if (pcm != null) ArrayPool<short>.Shared.Return(pcm);
        }
    }

    /// <summary>Forwards Common's TCP status messages (raised on its threads) to the worker queue.</summary>
    private sealed class StatusListener : IHandle<TCPClientStatusMessage>, IHandle<SRClientUpdateMessage>
    {
        private readonly SRSGateway _gateway;

        public StatusListener(SRSGateway gateway)
        {
            _gateway = gateway;
        }

        public Task HandleAsync(TCPClientStatusMessage message, CancellationToken cancellationToken)
        {
            if (!message.Connected) _gateway._srsClosed.Set();
            _gateway.Enqueue(new GatewayEvent(message.Connected ? EventKind.SRSConnected : EventKind.SRSDisconnected));
            return Task.CompletedTask;
        }

        // debug (SRS_GATEWAY_DUMP=1): every client connect/update/disconnect the server tells us about
        public Task HandleAsync(SRClientUpdateMessage message, CancellationToken cancellationToken)
        {
            if (DumpPackets)
                Logger.Info(
                    $"CLIENT {(message.Connected ? "update" : "DISCONNECT")} {message.SrClient?.Name} guid={message.SrClient?.ClientGuid} gw={message.SrClient?.GatewayClient}");
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Turns one peer's 48 kHz 10 ms frames into 40 ms Opus frames encoded at 16 kHz, the same format
    /// the SRS client, External Audio and the DIS gateway send (SRS's MIC_SAMPLE_RATE / MIC_INPUT_AUDIO_LENGTH_MS).
    /// </summary>
    private sealed class PeerEncoder : IDisposable
    {
        private const int EncodeRate = 16000;
        private const int Decimation = SampleRate / EncodeRate; // 3
        private const int EncodeFrameSamples = EncodeRate / 1000 * FrameMs; // 640

        private readonly OpusEncoder _encoder = OpusEncoder.Create(EncodeRate, 1, OpusApplication.Voip);
        private readonly short[] _frame = new short[EncodeFrameSamples];
        private readonly byte[] _frameBytes = new byte[EncodeFrameSamples * 2];
        private int _filled; // 16 kHz samples in _frame
        private int _phase; // input samples gathered towards the next output sample
        private int _sum;

        // SRS timestamps received audio as PacketNumber x frame length per sender, so each dummy
        // needs its own counter that only ever goes up (Reset leaves it alone)
        public ulong NextPacketNumber { get; set; } = 1;
        public bool Relaying { get; set; }
        public int PacketsSent { get; set; }
        public Transmission? LastTransmission { get; set; }
        public DateTime TailUntil { get; set; }

        public byte[]? Add(ReadOnlySpan<short> pcm)
        {
            byte[]? result = null;
            foreach (var sample in pcm)
            {
                // 48 -> 16 kHz: average each group of 3 (a simple low-pass; voice is band-limited by the radio anyway)
                _sum += sample;
                if (++_phase < Decimation) continue;
                _frame[_filled++] = (short)(_sum / Decimation);
                _phase = 0;
                _sum = 0;

                if (_filled == EncodeFrameSamples)
                {
                    _filled = 0;
                    Buffer.BlockCopy(_frame, 0, _frameBytes, 0, _frameBytes.Length);
                    var encoded = _encoder.Encode(_frameBytes, _frameBytes.Length, out var length);
                    if (length > 0) result = encoded.AsSpan(0, length).ToArray();
                }
            }

            return result;
        }

        public void Reset()
        {
            _filled = 0;
            _phase = 0;
            _sum = 0;
            Relaying = false;
            PacketsSent = 0;
            LastTransmission = null;
            TailUntil = default;
        }

        public void Dispose() => _encoder.Dispose();
    }
}