using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using NLog;
using LogManager = NLog.LogManager;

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
    private const int VoiceChatRadioMode = 1;
    private const int QueueCapacity = 4096; // ~8 s of audio for 5 talkers, plus state
    private static readonly TimeSpan SyncInterval = TimeSpan.FromSeconds(1);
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
    private readonly Dictionary<int, string> _aircraftTypes = new(); // aircraft type per mission slot unit id
    private readonly GatewayClient _srs;
    private Task _srsClosed = Task.CompletedTask; // done once the SRS connection has fully closed
    private DateTime _nextSync = DateTime.MinValue;
    private long _reportedDrops;

    // voice packets the server sent us, by GUID. Counted on the voice thread
    private readonly ConcurrentDictionary<string, int> _echoes = new();

    public SRSGateway(GatewayConfig config)
    {
        _config = config;
        _srs = new GatewayClient(config.GatewayName, () => new IPEndPoint(ResolveHost(config.SRSHost), config.SRSPort))
        {
            VoiceReceived = OnVoiceReceived,
            ClientChanged = DumpPackets ? DumpClient : null
        };
        _srs.UpdateNeeded += () => Enqueue(new GatewayEvent(EventKind.SRSChanged));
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

                WaitForWork(reader, 100);
            }
            catch (Exception ex)
            {
                // never let the worker die: log and carry on
                Logger.Error(ex, "Gateway worker error");
                Thread.Sleep(100);
            }
        }

        _srsClosed = _srs.StopAsync();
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
                if (_peers.Remove(e.PeerId, out var gone)) _srs.Remove(gone.SRSGuid);
                if (_encoders.Remove(e.PeerId, out var encoder)) encoder.Dispose();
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

            case EventKind.SRSChanged:
                _nextSync = DateTime.MinValue;
                break;
        }
    }

    private void Housekeeping(DateTime now)
    {
        if (_srs.Update() && !_srs.IsConnected)
            foreach (var encoder in _encoders.Values)
                encoder.Reset();
        if (_srs.IsConnected) SyncDummies();
        UpdateAudioWanted(); // also closes relays whose tail has run out

        // forget aircraft nobody is in that have not reported for a while (destroyed / despawned)
        foreach (var id in _aircraft.Where(a => now - a.Value.LastUpdate > AircraftExpiry &&
                                                _peers.Values.All(p => p.ObjectId != a.Key))
                     .Select(a => a.Key).ToList())
            _aircraft.Remove(id);

        foreach (var guid in _echoes.Keys)
            if (_echoes.TryRemove(guid, out var count) && _srs.Contains(guid))
                Logger.Info($"SRS server forwarded {count} packets from " +
                            (_peers.Values.FirstOrDefault(p => p.SRSGuid == guid)?.Name ?? guid));

        var dropped = Interlocked.Read(ref _dropped);
        if (dropped != _reportedDrops)
        {
            Logger.Warn($"Gateway queue full: dropped {dropped - _reportedDrops} events");
            _reportedDrops = dropped;
        }
    }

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

    /// <summary>
    /// As a Gateway connection, SRS sends us every voice packet on the server. We don't play any of it, but those of
    /// our own dummies show what the server actually forwarded. Called on the voice thread.
    /// </summary>
    private void OnVoiceReceived(byte[] bytes)
    {
        var guid = Encoding.ASCII.GetString(bytes, bytes.Length - 22, 22);
        if (DumpPackets) DumpPacket(bytes, guid);
        _echoes.AddOrUpdate(guid, 1, (_, count) => count + 1);
    }

    // ---------------------------------------------------------------- dummies

    /// <summary>
    /// Brings SRS's gateway clients in line with the DCS players: register or update a dummy for each
    /// player in a unit, and withdraw it if they leave the unit or a real SRS client takes their seat.
    /// </summary>
    private void SyncDummies()
    {
        var ourGuids = _peers.Values.Select(p => p.SRSGuid).ToHashSet();

        var realSeats = new HashSet<(uint unitId, int seat)>();
        foreach (var client in _config.WithdrawForRealSRSClients ? _srs.RealClients : [])
        {
            if (client.RadioInfo == null || ourGuids.Contains(client.ClientGuid)) continue;
            if (client.RadioInfo.unitId != 0) realSeats.Add((client.RadioInfo.unitId, client.Seat));
        }

        foreach (var peer in _peers.Values)
        {
            var taken = realSeats.Contains((peer.ObjectId, peer.Seat));
            if (peer.ObjectId != 0 && peer.Side != 0 && !taken)
                _srs.Set(BuildDummy(peer));
            else if (_srs.Remove(peer.SRSGuid))
                Logger.Info(taken
                    ? $"Real SRS client in unit {peer.ObjectId} seat {peer.Seat}: withdrawing {peer.Name}"
                    : $"Withdrawing {peer.Name} (left unit)");
        }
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
            encoder = new PeerEncoder(peer.SRSGuid);
            _encoders[peerId] = encoder;
        }

        var transmission = _srs.IsConnected ? RelayTransmission(peer, encoder) : null;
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

        _srs.Send(encoder.Sender, opus, transmission.Value.Frequencies, transmission.Value.Modulations,
            transmission.Value.Encryptions, peer.ObjectId);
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
        if (_srs.IsConnected)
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

        return encoder.Relaying && now < encoder.TailUntil && _srs.Contains(peer.SRSGuid)
            ? encoder.LastTransmission
            : null;
    }

    /// <summary>The radios this peer is transmitting on right now, or null if they are not on the radio.</summary>
    private Transmission? CurrentTransmission(DCSPeer peer, bool requireSettled = false)
    {
        if (peer.VoiceMode != VoiceChatRadioMode || peer.ObjectId == 0) return null;
        if (!_srs.Contains(peer.SRSGuid)) return null; // no dummy: not relayed (e.g. real SRS client)
        if (requireSettled && !_srs.IsSettled(peer.SRSGuid)) return null; // SRS clients may not know it yet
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
        SRSChanged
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

    // debug (SRS_GATEWAY_DUMP=1): every client connect/update/disconnect the server tells us about
    private static void DumpClient(SRClientBase client, bool connected)
    {
        Logger.Info(
            $"CLIENT {(connected ? "update" : "DISCONNECT")} {client.Name} guid={client.ClientGuid} gw={client.GatewayClient}");
    }

    /// <summary>
    /// Turns one peer's 48 kHz 10 ms frames into 40 ms Opus frames encoded at 16 kHz, the same format
    /// the SRS client, External Audio and the DIS gateway send (SRS's MIC_SAMPLE_RATE / MIC_INPUT_AUDIO_LENGTH_MS).
    /// </summary>
    private sealed class PeerEncoder(string guid) : IDisposable
    {
        private static readonly int Decimation = SampleRate / Constants.MIC_SAMPLE_RATE; // 3

        private readonly VoiceEncoder _encoder = new();
        private readonly List<byte[]> _frames = new();
        private readonly short[] _sample = new short[1]; // at 16 kHz
        private int _phase; // input samples gathered towards the next output sample
        private int _sum;

        /// <summary>Numbers the packets of this dummy. Reset leaves it alone.</summary>
        public VoiceSender Sender { get; } = new(guid);

        public bool Relaying { get; set; }
        public int PacketsSent { get; set; }
        public Transmission? LastTransmission { get; set; }
        public DateTime TailUntil { get; set; }

        public byte[]? Add(ReadOnlySpan<short> pcm)
        {
            _frames.Clear();
            foreach (var sample in pcm)
            {
                // 48 -> 16 kHz: average each group of 3 (a simple low-pass; voice is band-limited by the radio anyway)
                _sum += sample;
                if (++_phase < Decimation) continue;
                _sample[0] = (short)(_sum / Decimation);
                _phase = 0;
                _sum = 0;
                _encoder.Add(_sample, _frames);
            }

            return _frames.Count > 0 ? _frames[0] : null; // 10 ms can't complete more than one
        }

        public void Reset()
        {
            _encoder.Discard();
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