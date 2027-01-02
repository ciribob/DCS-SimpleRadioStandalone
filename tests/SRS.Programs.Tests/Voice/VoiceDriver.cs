using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using NAudio.Wave;
using SRS.Audio.Devices.Wasapi;
using SRS.Audio.Receiving;
using SRS.Audio.Recording;
using SRS.Client.Core;
using SRS.Client.Desktop;
using SRS.Client.Core.Voice;
using SRS.Client.Net;
using SRS.Client.WPF;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;
using SRS.Settings;
using SRS.Settings.Input;

namespace SRS.Programs.Tests.Voice;

/// <summary>
///     The client's voice between microphone, server and mixer. Everything that depends on how the client is built is in
///     here, so the tests and their recordings stay the same while the code behind them changes.
/// </summary>
internal sealed class VoiceDriver : IDisposable
{
    private readonly PushToTalk _ptt;
    private readonly VoiceReceiver _receiver;
    private readonly VoiceTransmitter _transmitter;
    private Microphone _microphone;
    private VoiceMixer _mixer;
    private readonly FakeServer _server = new();
    private readonly ClientSession _session = TestClient.Session;
    private readonly RadioSendingState _oldSending;
    private readonly RadioReceivingState[] _oldReceiving;
    private readonly VoiceConnection _udp;

    public VoiceDriver()
    {
        _oldSending = Sending;
        _oldReceiving = (RadioReceivingState[])Receiving.Clone();
        TestClient.Settings.Update(_ => new ClientSettings());
        Profile(_ => new ProfileSettings());
        _session.Player.Change(r => r.Reset());
        _session.Player.Side.Reset();
        _session.Player.Sending = new RadioSendingState();
        for (var i = 0; i < Receiving.Length; i++) Receiving[i] = new RadioReceivingState();
        _session.InhibitTransmit(false);
        _session.Clients.Clear();
        _session.Clients[Guid] = new RemoteClient { ClientGuid = Guid, Name = "Me" };

        _udp = new VoiceConnection(Guid, _server.Endpoint);
        _udp.Connect();
        _ptt = new PushToTalk(_session) { CanSend = () => _transmitter.CanSend() };
        _transmitter = new VoiceTransmitter(_session, _ptt, _udp, new VoiceSender(Guid));
        _receiver = new VoiceReceiver(_session, _ptt, _udp, new Output(this));
        _receiver.Start();
        if (!SpinWait.SpinUntil(() => _udp.Ready, 5000)) throw new TimeoutException("no answer from the server");
    }

    public string Guid => _session.Guid;
    public void Change(Action<PlayerRadios> change) => _session.Player.Change(change);
    public PlayerRadios Radios => _session.Player.Radios;
    public RadioReceivingState[] Receiving => _session.Player.Receiving;
    public RadioSendingState Sending => _session.Player.Sending;

    /// <summary>What went to the mixer.</summary>
    public ConcurrentQueue<ClientAudio> Played { get; } = new();

    public void Dispose()
    {
        _receiver.Stop();
        _microphone?.Dispose();
        _udp.RequestStop();
        _server.Dispose();
        _session.Clients.Clear();

        // other tests use the same session
        _session.Player.Change(r => r.Reset());
        _session.Player.Side.Reset();
        _session.Player.Sending = _oldSending;
        _oldReceiving.CopyTo(Receiving, 0);
        _session.InhibitTransmit(false);
        _session.Server.Decode(new Dictionary<string, string>());
        Settings(_ => new ClientSettings());
        Profile(_ => new ProfileSettings());
    }

    public void Profile(Func<ProfileSettings, ProfileSettings> change) =>
        TestClient.Settings.Profiles.Update(change);

    public void Settings(Func<ClientSettings, ClientSettings> change) => TestClient.Settings.Update(change);
    public void Server(Dictionary<string, string> settings) => _session.Server.Decode(settings);
    public void OtherClient(RemoteClient client) => _session.Clients[client.ClientGuid] = client;
    public void Position(LatLngPosition position) => _session.Player.Side.LngLngPosition = position;
    public void Inhibit(bool on) => _session.InhibitTransmit(on);

    /// <summary>The keys that are down.</summary>
    public void Press(params InputBinding[] bindings) => _ptt.Update(bindings);

    /// <summary>One frame from the microphone, already encoded.</summary>
    public ClientAudio Talk(byte[] opus, bool voice) => _transmitter.Send(opus, voice);

    /// <summary>The server sends a packet.</summary>
    public void Receive(UDPVoicePacket packet) => _udp.EncodedAudio.Add(packet.EncodePacket());

    /// <summary>What the server got so far.</summary>
    public List<UDPVoicePacket> Sent => _server.Received.ToList();

    /// <summary>Microphone audio as Windows delivers it: 16 kHz, mono.</summary>
    public void Capture(IEnumerable<float[]> buffers)
    {
        var context = new SessionAudioContext(_session);
        _microphone?.Dispose();
        _microphone = new Microphone(_session, context, new AudioRecordingManager(context),
            _transmitter.Send);
        foreach (var buffer in buffers) _microphone.Add(buffer);
    }

    public float MicrophoneLevel => _microphone.Level;

    public void StartMixing()
    {
        var context = new SessionAudioContext(_session);
        _mixer = new VoiceMixer(context, new AudioRecordingManager(context));
    }

    public void Play(ClientAudio audio) => ((IVoiceOutput)_mixer).Play(audio);
    public void RemoveSender(string guid) => _mixer.RemoveSender(ShortGuid.Decode(guid.PadRight(22, '-')));

    /// <summary>What goes to the speakers next: 48 kHz, stereo.</summary>
    public float[] Hear(int milliseconds)
    {
        var samples = new float[milliseconds * 96];
        _mixer.Output.Read(samples);
        return samples;
    }

    private sealed class Output(VoiceDriver driver) : IVoiceOutput
    {
        public void Play(ClientAudio audio) => driver.Played.Enqueue(audio);
    }

    /// <summary>Answers pings and keeps every voice packet.</summary>
    private sealed class FakeServer : IDisposable
    {
        private readonly UdpClient _socket = new(new IPEndPoint(IPAddress.Loopback, 0));

        public FakeServer()
        {
            new Thread(Run) { IsBackground = true }.Start();
        }

        public IPEndPoint Endpoint => (IPEndPoint)_socket.Client.LocalEndPoint;
        public ConcurrentQueue<UDPVoicePacket> Received { get; } = new();

        public void Dispose() => _socket.Dispose();

        private void Run()
        {
            try
            {
                while (true)
                {
                    IPEndPoint from = null;
                    var bytes = _socket.Receive(ref from);
                    if (bytes.Length == 22) _socket.Send(bytes, bytes.Length, from);
                    else if (UDPVoicePacket.DecodeVoicePacket(bytes) is { } packet) Received.Enqueue(packet);
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
            }
        }
    }
}
