using System;
using System.Runtime.InteropServices;
using NAudio.Effects;
using NAudio.Wave;
using NLog;
using SRS.Audio;
using SRS.Audio.Codecs;
using SRS.Audio.Devices;
using SRS.Audio.Dsp;
using SRS.Audio.Effects;
using SRS.Audio.Mixing;
using SRS.Audio.ThirdParty.Opus;
using SRS.Audio.ThirdParty.Opus.Core;
using SRS.Protocol;
using SRS.Settings;
using Application = SRS.Audio.ThirdParty.Opus.Application;

namespace SRS.Client.Core.Voice;

/// <summary>
///     Lets the player hear their own microphone, as others would, without a server. Start the speakers first, then the
///     microphone, to know which one doesn't work.
/// </summary>
public sealed class VoicePreview(ClientSettingsStore settings, IAudioBackend devices) : IDisposable
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly float[] _frame = new float[Constants.MIC_SEGMENT_FRAMES];

    private OpusDecoder? _decoder;
    private NoiseSuppressionEffect? _denoiser;
    private VoiceEncoder? _encoder;
    private int _filled;
    private IAudioStream? _microphone;
    private BufferedWaveProvider? _sound;
    private float _speakerBoost = 1.0f;
    private IAudioStream? _speakers;
    private VolumeSampleProviderWithPeak? _volume;

    /// <summary>What the volume is multiplied with.</summary>
    public float SpeakerBoost
    {
        get => _speakerBoost;
        set
        {
            _speakerBoost = value;
            if (_volume != null) _volume.Volume = value;
        }
    }

    /// <summary>In dB. -100 while there is nothing.</summary>
    public float MicrophoneLevel { get; private set; } = -100;

    public float SpeakerLevel { get; private set; } = -100;

    /// <param name="deviceId">Null for the default.</param>
    public void StartSpeakers(string? deviceId = null)
    {
        _sound = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1))
        {
            ReadFully = true,
            DiscardOnBufferOverflow = true
        };

        //add final volume boost to all mixed audio
        _volume = new VolumeSampleProviderWithPeak(new RadioFilter(_sound.ToSampleProvider()),
            peak => SpeakerLevel = (float)Decibels.ConvertFloatToDB(peak)) { Volume = SpeakerBoost };

        _speakers = devices.OpenOutput(deviceId, _volume, TimeSpan.FromMilliseconds(80));
        _speakers.Start();
    }

    /// <param name="deviceId">Null for the default.</param>
    public void StartMicrophone(string? deviceId = null)
    {
        _denoiser = new NoiseSuppressionEffect();
        _denoiser.Configure(WaveFormat.CreateIeeeFloatWaveFormat(Constants.MIC_SAMPLE_RATE, 1));
        _encoder = new VoiceEncoder();
        _decoder = OpusDecoder.Create(Constants.OUTPUT_SAMPLE_RATE, 1);

        devices.Unmute(deviceId);
        _microphone = devices.OpenInput(deviceId, Constants.MIC_SAMPLE_RATE, Add);
        _microphone.Start();
    }

    private void Add(ReadOnlySpan<float> samples)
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
                PlayFrame();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error encoding Opus! " + ex.Message);
            }
        }
    }

    private void PlayFrame()
    {
        if (_denoiser == null || _encoder == null || _decoder == null || _sound == null) return;

        _denoiser.Bypass = !settings.Current.Denoise;
        _denoiser.Process(_frame);
        MicrophoneLevel = (float)Decibels.CalculateRMS(_frame);

        var encoded = _encoder.Encode(_frame);
        if (encoded == null)
        {
            Logger.Error($"Invalid Bytes for Encoding - {_frame.Length} should be {Constants.MIC_SEGMENT_FRAMES} ");
            return;
        }

        var decoded = new float[_decoder.GetSamplesCount(encoded)];
        _decoder.DecodeFloat(encoded, decoded);
        _sound.AddSamples(MemoryMarshal.AsBytes(decoded.AsSpan()));
    }

    public void Dispose()
    {
        // its thread uses the codec
        _microphone?.Dispose();
        _microphone = null;

        _speakers?.Dispose();
        _speakers = null;

        _encoder?.Dispose();
        _encoder = null;

        _decoder?.Dispose();
        _decoder = null;

        _denoiser = null;

        SpeakerLevel = -100;
        MicrophoneLevel = -100;
    }
}