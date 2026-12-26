using System;
using System.Net;
using NLog;
using SRS.Audio.Recording;
using SRS.Client.Net;

namespace SRS.Client.Core.Voice;

/// <summary>
///     The voice of a client on a server. A program feeds sound from a microphone into <see cref="Microphone" />, plays
///     <see cref="VoiceMixer.Output" /> of <see cref="Mixer" /> and reports keys to <see cref="PushToTalk" />, all of them
///     optional. For another connection, make another one.
/// </summary>
public sealed class VoiceClient : IDisposable
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly VoiceConnection _connection;
    private readonly VoiceReceiver _receiver;
    private readonly AudioRecordingManager _recording;
    private readonly ClientSession _session;
    private readonly VoiceTransmitter _transmitter;

    /// <param name="detector">For voice activation (VOX). Without it, every sound counts as speech.</param>
    public VoiceClient(ClientSession session, IPEndPoint server, IVoiceDetector? detector = null)
    {
        _session = session;
        var context = new SessionAudioContext(session);
        _recording = new AudioRecordingManager(context);
        _connection = new VoiceConnection(session.Guid, server);
        PushToTalk = new PushToTalk(session);
        Mixer = new VoiceMixer(context, _recording);
        _transmitter = new VoiceTransmitter(session, PushToTalk, _connection, session.Voice, Mixer);
        _receiver = new VoiceReceiver(session, PushToTalk, _connection, Mixer);
        Microphone = new Microphone(session, context, _recording, detector, _transmitter.Send);
    }

    public PushToTalk PushToTalk { get; }
    public VoiceMixer Mixer { get; }
    public Microphone Microphone { get; }

    /// <summary>Whether voice gets through to the server.</summary>
    public bool Ready => _connection.Ready;

    /// <summary>Stop feeding the microphone and reading the output first.</summary>
    public void Dispose()
    {
        Stop();
        Mixer.Clear();
        Microphone.Dispose();
        _connection.RequestStop();
        _recording.Stop();
    }

    /// <summary>Completes the files of a recording. For a program that ends, and can't wait for the connection.</summary>
    public void StopRecording()
    {
        _recording.Stop();
    }

    /// <summary>Voice starts or stops getting through to the server. Raised on the voice thread.</summary>
    public event Action<bool> ReadyChanged
    {
        add => _connection.ReadyChanged += value;
        remove => _connection.ReadyChanged -= value;
    }

    public void Start()
    {
        _connection.Connect();
        _receiver.Start();
        _recording.Start(_session.Guid);
    }

    /// <summary>No more sound comes from it, so nothing else would end a transmission.</summary>
    internal void MicrophoneLost()
    {
        Microphone.Lost();
        _transmitter.End();
        Logger.Warn("The microphone is gone. Nothing is sent until it is back");
    }

    /// <summary>Stops playing what is received. The player no longer shows as sending.</summary>
    public void Stop()
    {
        _receiver.Stop();
        _transmitter.Stop();
    }
}