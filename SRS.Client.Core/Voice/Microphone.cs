using System;
using System.Runtime.InteropServices;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Recording;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;

/// <summary>
///     Turns sound from a microphone into frames of 40 ms: voice detection, noise suppression, encoding. Where the sound
///     comes from is the program's business.
/// </summary>
public sealed class Microphone : IDisposable
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IVoiceDetector _detector;
    private readonly OpusEncoder _encoder;
    private readonly short[] _frame = new short[Constants.MIC_SEGMENT_FRAMES];
    private readonly ClientAudioProvider _own;
    private readonly byte[] _pcm = new byte[Constants.MIC_SEGMENT_FRAMES * 2];
    private readonly AudioRecordingManager _recording;
    private readonly Func<byte[], bool, ClientAudio> _send;
    private readonly ClientSession _session;
    private readonly SpeexProcessor _speex;
    private int _errors;
    private int _filled;

    internal Microphone(ClientSession session, SessionAudioContext context, AudioRecordingManager recording,
        IVoiceDetector detector, Func<byte[], bool, ClientAudio> send)
    {
        _session = session;
        _recording = recording;
        _detector = detector;
        _send = send;
        _own = new ClientAudioProvider(context);
        _encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);
        _encoder.ForwardErrorCorrection = false;
        _speex = new SpeexProcessor(session.Settings, Constants.MIC_SEGMENT_FRAMES, Constants.MIC_SAMPLE_RATE);
    }

    /// <summary>The loudness of the last frame, in dB. It also shows while the player isn't talking.</summary>
    public float Level { get; private set; } = -100;

    public void Dispose()
    {
        _encoder.Dispose();
        _speex.Dispose();
    }

    /// <summary>The player's own voice as others get it, 48 kHz mono. Raised on the thread that calls <see cref="Add" />.</summary>
    public event Action<float[]> Sent;

    /// <summary>Takes any amount of sound, 16 kHz mono. Always call it from the same thread.</summary>
    public void Add(ReadOnlySpan<short> samples)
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

    private void SendFrame()
    {
        // before the noise suppression changes it
        var speech = !_session.Settings.Current.Vox || _detector == null || HasSpeech();

        _speex.Process(new ArraySegment<short>(_frame));
        Level = (float)VolumeConversionHelper.CalculateRMS(_frame);

        MemoryMarshal.AsBytes(_frame.AsSpan()).CopyTo(_pcm);
        var encoded = _encoder.Encode(_pcm, _pcm.Length, out var length);
        if (encoded == null || length <= 0)
        {
            Logger.Error($"Invalid Bytes for Encoding - {_frame.Length} should be {Constants.MIC_SEGMENT_FRAMES} ");
            return;
        }

        var sent = _send(encoded.AsSpan(0, length).ToArray(), speech);
        if (sent == null) return;

        var own = _own.Read(sent.ReceivedRadio, _own.AddClientAudioSamples(sent));
        if (own == null) return;

        Sent?.Invoke(own.Audio);
        _recording.AppendPlayerAudio(own.Audio, own.Audio.Length, sent.ReceivedRadio);
    }

    private bool HasSpeech()
    {
        // the detector ignores background hum well, but not loud or distant voices
        var settings = _session.Settings.Current;
        var half = _frame.Length / 2;
        return (_detector.HasSpeech(_frame.AsSpan(0, half), settings.VoxMode) ||
                _detector.HasSpeech(_frame.AsSpan(half), settings.VoxMode))
               && VolumeConversionHelper.CalculateRMS(_frame) > settings.VoxMinimumDb;
    }
}