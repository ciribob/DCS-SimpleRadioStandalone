using System;
using System.Runtime.InteropServices;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Wave;
using NLog;
using Application = Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Application;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

/// <summary>Lets the player hear their own microphone, as others would.</summary>
internal class AudioPreview
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly AudioInputSingleton _audioInputSingleton = AudioInputSingleton.Instance;
    private readonly AudioOutputSingleton _audioOutputSingleton = AudioOutputSingleton.Instance;
    private readonly short[] _frame = new short[Constants.MIC_SEGMENT_FRAMES];
    private readonly object _lock = new();
    private readonly byte[] _pcm = new byte[Constants.MIC_SEGMENT_FRAMES * 2];

    private OpusDecoder _decoder;
    private OpusEncoder _encoder;
    private int _filled;
    private IAudioStream _microphone;
    private BufferedWaveProvider _sound;
    private float _speakerBoost = 1.0f;
    private IAudioStream _speakers;
    private SpeexProcessor _speex;
    private VolumeSampleProviderWithPeak _volume;

    public bool IsPreviewing => _speakers != null;

    public float SpeakerBoost
    {
        get => _speakerBoost;
        set
        {
            _speakerBoost = value;
            if (_volume != null) _volume.Volume = value;
        }
    }

    public float MicMax { get; private set; } = -100;
    public float SpeakerMax { get; private set; } = -100;

    public void StartPreview()
    {
        try
        {
            _sound = new BufferedWaveProvider(new WaveFormat(Constants.OUTPUT_SAMPLE_RATE, 16, 1))
            {
                ReadFully = true,
                DiscardOnBufferOverflow = true
            };

            //add final volume boost to all mixed audio
            _volume = new VolumeSampleProviderWithPeak(new RadioFilter(_sound.ToSampleProvider()),
                peak => SpeakerMax = (float)VolumeConversionHelper.ConvertFloatToDB(peak)) { Volume = SpeakerBoost };

            _speakers = AudioDevices.Backend.OpenOutput(_audioOutputSingleton.SelectedAudioOutput.Id, _volume,
                TimeSpan.FromMilliseconds(80));
            _speakers.Start();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting audio Output - Quitting! " + ex.Message);
            AudioErrorDialogs.ShowOutput("Problem Initialising Audio Output!");
            Environment.Exit(1);
        }

        try
        {
            _speex = new SpeexProcessor(ClientSettingsStore.Instance, Constants.MIC_SEGMENT_FRAMES,
                Constants.MIC_SAMPLE_RATE);
            _encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);
            _encoder.ForwardErrorCorrection = false;
            _decoder = OpusDecoder.Create(Constants.OUTPUT_SAMPLE_RATE, 1);
            _decoder.ForwardErrorCorrection = false;
            _decoder.MaxDataBytes = Constants.OUTPUT_SAMPLE_RATE * 4;

            _microphone = AudioDevices.Backend.OpenInput(_audioInputSingleton.SelectedAudioInput.Id,
                Constants.MIC_SAMPLE_RATE, Add);
            _microphone.Start();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting audio Input - Quitting! " + ex.Message);
            AudioErrorDialogs.ShowInput();
            Environment.Exit(1);
        }
    }

    private void Add(ReadOnlySpan<short> samples)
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
        _speex.Process(new ArraySegment<short>(_frame));
        MicMax = (float)VolumeConversionHelper.CalculateRMS(_frame);

        MemoryMarshal.AsBytes(_frame.AsSpan()).CopyTo(_pcm);
        var encoded = _encoder.Encode(_pcm, _pcm.Length, out var length);
        if (encoded == null || length <= 0)
        {
            Logger.Error($"Invalid Bytes for Encoding - {_frame.Length} should be {Constants.MIC_SEGMENT_FRAMES} ");
            return;
        }

        var decoded = _decoder.Decode(encoded.AsSpan(0, length).ToArray(), length, out var decodedLength);
        _sound.AddSamples(decoded, 0, decodedLength);
    }

    public void StopEncoding()
    {
        lock (_lock)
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

            _speex?.Dispose();
            _speex = null;

            SpeakerMax = -100;
            MicMax = -100;
        }
    }
}