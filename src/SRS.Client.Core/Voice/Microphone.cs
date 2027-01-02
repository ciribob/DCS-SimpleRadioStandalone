using System;
using NAudio.Dsp;
using NAudio.Effects;
using NAudio.Wave;
using NLog;
using SRS.Audio;
using SRS.Audio.Codecs;
using SRS.Audio.Mixing;
using SRS.Audio.Receiving;
using SRS.Audio.Recording;
using SRS.Protocol;

namespace SRS.Client.Core.Voice;

/// <summary>
///     Turns sound from a microphone into frames of 40 ms: noise suppression, voice detection, encoding. Where the sound
///     comes from is the program's business.
/// </summary>
public sealed class Microphone : IDisposable, ITransmissionFrameSink
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan FrameLength = TimeSpan.FromMilliseconds(Constants.MIC_INPUT_AUDIO_LENGTH_MS);
    private readonly NoiseSuppressionEffect _denoiser = new();
    private readonly VoiceActivityDetector _detector = new(Constants.MIC_SAMPLE_RATE, Constants.MIC_INPUT_AUDIO_LENGTH_MS);
    private readonly VoiceEncoder _encoder = new();
    private readonly float[] _frame = new float[Constants.MIC_SEGMENT_FRAMES];
    private readonly ClientAudioProvider _own;
    private readonly AudioRecordingManager _recording;
    private readonly Func<byte[], bool, ClientAudio?> _send;
    private readonly ClientSession _session;
    private int _errors;
    private int _filled;

    internal Microphone(ClientSession session, SessionAudioContext context, AudioRecordingManager recording,
        Func<byte[], bool, ClientAudio?> send)
    {
        _session = session;
        _recording = recording;
        _send = send;
        _own = new ClientAudioProvider(ShortGuid.Decode(session.Guid), context, _ => this);
        _denoiser.Configure(WaveFormat.CreateIeeeFloatWaveFormat(Constants.MIC_SAMPLE_RATE, 1));
    }

    /// <summary>The loudness of the last frame, in dB. It also shows while the player isn't talking.</summary>
    public float Level { get; private set; } = -100;

    /// <summary>The player's own voice as others get it.</summary>
    void ITransmissionFrameSink.AddTransmissionFrame(TransmissionFrame frame)
    {
        using (frame)
        {
            Sent?.Invoke(frame.Audio.Span.ToArray());
            _recording.AppendPlayerAudio(frame.Audio.Span, frame.Receiver.ReceivedRadio);
        }
    }

    public void Dispose()
    {
        _encoder.Dispose();
        _own.Dispose();
    }

    /// <summary>The player's own voice as others get it, 48 kHz mono. Raised on the thread that calls <see cref="Add" />.</summary>
    public event Action<float[]>? Sent;

    /// <summary>Takes any amount of sound, 16 kHz mono. Always call it from the same thread.</summary>
    public void Add(ReadOnlySpan<float> samples)
    {
        while (samples.Length > 0)
        {
            var count = Math.Min(samples.Length, _frame.Length - _filled);
            samples[..count].CopyTo(_frame.AsSpan(_filled));
            samples = samples[count..];
            _filled += count;
            if (_filled < _frame.Length) return;

            _filled = 0;
            try
            {
                SendFrame();
                _errors = 0;
            }
            catch (Exception ex)
            {
                // this would come 25 times a second
                _errors++;
                if (_errors < 10) Logger.Error(ex, "Error encoding Opus! " + ex.Message);
                else if (_errors == 10) Logger.Error(ex, "Final Log of Error encoding Opus! " + ex.Message);
            }
        }
    }

    internal void Lost()
    {
        _filled = 0;
        _detector.Reset();
        Level = -100;
    }

    private void SendFrame()
    {
        var settings = _session.Settings.Current;
        _denoiser.Bypass = !settings.Denoise;
        _denoiser.Process(_frame);

        var speech = !settings.VOX || HasSpeech(settings.VOXMinimumDb);
        Level = (float)Decibels.CalculateRMS(_frame);

        var encoded = _encoder.Encode(_frame);
        if (encoded == null)
        {
            Logger.Error($"Invalid Bytes for Encoding - {_frame.Length} should be {Constants.MIC_SEGMENT_FRAMES} ");
            return;
        }

        var sent = _send(encoded, speech);
        if (sent == null) return;

        _own.AddClientAudioSamples(sent);
        _own.Tick(FrameLength);
    }

    private bool HasSpeech(double minimumDb)
    {
        // the detector compares with the noise it has heard so far, the setting is absolute
        _detector.ThresholdDb = (float)minimumDb - _detector.NoiseFloorDb;
        foreach (var sample in _frame) _detector.Process(sample);
        return _detector.IsVoiceActive;
    }
}
