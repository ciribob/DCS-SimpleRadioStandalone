using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.Voice;

/// <summary>
///     The client's voice between microphone, server and mixer. Everything that depends on how the client is built is in
///     here, so the tests and their recordings stay the same while the code behind them changes.
/// </summary>
internal sealed class VoiceDriver : IDisposable
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly Manager _manager;
    private readonly UDPClientAudioProcessor _processor;
    private readonly FakeServer _server = new();
    private readonly ClientSession _session = CurrentClient.Session;
    private readonly Client.Network.Models.RadioSendingState _oldSending;
    private readonly RadioReceivingState[] _oldReceiving;
    private readonly UDPVoiceHandler _udp;

    public VoiceDriver()
    {
        _oldSending = Sending;
        _oldReceiving = (RadioReceivingState[])Receiving.Clone();
        ClientSettingsStore.Instance.Update(_ => new ClientSettings());
        Profile(_ => new ProfileSettings());
        _session.Player.Radios.Reset();
        _session.Player.Side.Reset();
        _session.Player.Sending = new Client.Network.Models.RadioSendingState();
        for (var i = 0; i < Receiving.Length; i++) Receiving[i] = new RadioReceivingState();
        _session.InhibitTransmit(false);
        _session.Clients.Clear();
        _session.Clients[Guid] = new SRClientBase { ClientGuid = Guid, Name = "Me" };

        typeof(AudioInputSingleton).GetProperty("MicrophoneAvailable")!.SetValue(AudioInputSingleton.Instance, true);
        _udp = new UDPVoiceHandler(Guid, _server.Endpoint);
        _udp.Connect();
        _manager = new Manager(this);
        _processor = new UDPClientAudioProcessor(_udp, _manager, Guid);
        new Thread(() => Call(_processor, "UdpAudioDecode")) { IsBackground = true }.Start();
        if (!SpinWait.SpinUntil(() => _udp.Ready, 5000)) throw new TimeoutException("no answer from the server");
    }

    public string Guid => _session.Guid;
    public DCSPlayerRadioInfo Radios => _session.Player.Radios;
    public RadioReceivingState[] Receiving => _session.Player.Receiving;
    public Client.Network.Models.RadioSendingState Sending => _session.Player.Sending;

    /// <summary>What went to the mixer, and the tones for the player's own transmissions.</summary>
    public ConcurrentQueue<ClientAudio> Played { get; } = new();

    public ConcurrentQueue<string> Tones { get; } = new();

    public void Dispose()
    {
        Set(_manager, "_udpVoiceHandler", null);
        ((CancellationTokenSource)Get(_processor, "_stopFlag"))?.Cancel();
        _udp.RequestStop();
        _server.Dispose();
        _session.Clients.Clear();

        // other tests use the same session
        _session.Player.Radios.Reset();
        _session.Player.Side.Reset();
        _session.Player.Sending = _oldSending;
        _oldReceiving.CopyTo(Receiving, 0);
        _session.InhibitTransmit(false);
        _session.Server.Decode(new Dictionary<string, string>());
        Settings(_ => new ClientSettings());
        Profile(_ => new ProfileSettings());
    }

    public void Profile(Func<ProfileSettings, ProfileSettings> change) =>
        ClientSettingsStore.Instance.Profiles.Update(change);

    public void Settings(Func<ClientSettings, ClientSettings> change) => ClientSettingsStore.Instance.Update(change);
    public void Server(Dictionary<string, string> settings) => _session.Server.Decode(settings);
    public void OtherClient(SRClientBase client) => _session.Clients[client.ClientGuid] = client;
    public void Position(LatLngPosition position) => _session.Player.Side.LngLngPosition = position;
    public void Inhibit(bool on) => _session.InhibitTransmit(on);

    /// <summary>The keys that are down.</summary>
    public void Press(params InputBinding[] bindings)
    {
        var pressed = bindings.Select(binding => new InputBindState
        {
            IsActive = true, MainDevice = new InputDevice { InputBind = binding }
        }).ToList();
        Call(_processor, "PTTHandler", pressed);
    }

    /// <summary>One frame from the microphone, already encoded.</summary>
    public ClientAudio Talk(byte[] opus, bool voice) => _processor.Send(opus, opus.Length, voice);

    /// <summary>The server sends a packet.</summary>
    public void Receive(UDPVoicePacket packet) => _udp.EncodedAudio.Add(packet.EncodePacket());

    /// <summary>What the server got so far.</summary>
    public List<UDPVoicePacket> Sent => _server.Received.ToList();

    /// <summary>Microphone audio as Windows delivers it: 32 bit float, 48 kHz, stereo.</summary>
    public void Capture(IEnumerable<float[]> buffers)
    {
        _manager.InitEncodersSpeex();
        Call(_manager, "InitVox");
        Set(_manager, "_udpVoiceHandler", _udp);
        Set(_manager, "_udpClientAudioProcessor", _processor);
        Set(_manager, "_resampler", new EventDrivenResampler(false, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2),
            new WaveFormat(Constants.MIC_SAMPLE_RATE, 16, 1)));
        foreach (var buffer in buffers)
        {
            var bytes = new byte[buffer.Length * 4];
            Buffer.BlockCopy(buffer, 0, bytes, 0, bytes.Length);
            Call(_manager, "WasapiCaptureOnDataAvailable", null, new WaveInEventArgs(bytes, bytes.Length));
        }
    }

    public float MicrophoneLevel => _manager.MicMax;

    /// <summary>Mixes with the real mixer. Afterwards the driver hears and does nothing else.</summary>
    public void StartMixing()
    {
        Call(_manager, "InitMixers");
        _manager.Mixing = true;
    }

    public void Play(ClientAudio audio) => _manager.AddClientAudio(audio);

    public void RemoveSender(string guid) =>
        Call(_manager, "RemoveClientBuffer", new SRClientBase { ClientGuid = guid });

    /// <summary>What goes to the speakers next: 48 kHz, stereo.</summary>
    public float[] Hear(int milliseconds)
    {
        var samples = new float[milliseconds * 96];
        ((ISampleProvider)Get(_manager, "_finalMixdown")).Read(samples, 0, samples.Length);
        return samples;
    }

    private static object Call(object target, string method, params object[] arguments)
    {
        return Declaring(target, type => type.GetMethod(method, Private)).Invoke(target, arguments);
    }

    private static object Get(object target, string field)
    {
        return Declaring(target, type => type.GetField(field, Private)).GetValue(target);
    }

    private static void Set(object target, string field, object value)
    {
        Declaring(target, type => type.GetField(field, Private)).SetValue(target, value);
    }

    private static T Declaring<T>(object target, Func<Type, T> find) where T : class
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
            if (find(type) is { } found)
                return found;
        throw new MissingMemberException();
    }

    private sealed class Manager(VoiceDriver driver) : AudioManager(false)
    {
        public bool Mixing { get; set; }

        public override void AddClientAudio(ClientAudio audio)
        {
            if (Mixing) base.AddClientAudio(audio);
            else driver.Played.Enqueue(audio);
        }

        public override void
            PlaySoundEffectStartTransmit(int sendingOn, bool enc, float volume, Modulation modulation) =>
            driver.Tones.Enqueue($"start {sendingOn} encrypted={enc} {modulation}");

        public override void PlaySoundEffectEndTransmit(int sendingOn, float radioVolume, Modulation radioModulation) =>
            driver.Tones.Enqueue($"end {sendingOn} {radioModulation}");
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
                    else Received.Enqueue(UDPVoicePacket.DecodeVoicePacket(bytes));
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
            }
        }
    }
}