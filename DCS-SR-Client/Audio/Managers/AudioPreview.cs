using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using NLog;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Application = Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Application;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

internal class AudioPreview
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private readonly AudioInputSingleton _audioInputSingleton = AudioInputSingleton.Instance;
    private readonly AudioOutputSingleton _audioOutputSingleton = AudioOutputSingleton.Instance;

    private readonly WaveFormat TargetWaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(Constants.MIC_SAMPLE_RATE, 1);

    
    private readonly object lockob = new();

    private BufferedWaveProvider _buffBufferedWaveProvider;
    private OpusDecoder _decoder;
    private OpusEncoder _encoder;

    private float _speakerBoost = 1.0f;

    //private readonly CircularBuffer _circularBuffer = new CircularBuffer();

    private VolumeSampleProviderWithPeak _volumeSampleProvider;
    private WaveFileWriter _waveFile;

    private CaptureProvider _captureProvider;
    private WasapiPlayer _wasapiPlayer;

    public float MicBoost { get; set; } = 1.0f;

    public bool IsPreviewing => _wasapiPlayer != null;

    public float SpeakerBoost
    {
        get => _speakerBoost;
        set
        {
            _speakerBoost = value;
            if (_volumeSampleProvider != null) _volumeSampleProvider.Volume = value;
        }
    }

    public float MicMax { get; set; } = -100;
    public float SpeakerMax { get; set; } = -100;

    private static WasapiPlayer BuildPlayer(MMDevice device, IWaveProvider provider)
    {
        try
        {
            var player = new WasapiPlayerBuilder()
                .WithDevice(device)
                .WithCategory(AudioStreamCategory.GameChat)
                .WithLatency((int)Constants.OUTPUT_LATENCY.TotalMilliseconds) // for devices without low latency: the default is 200
                .WithLowLatency()
                .WithEventSync()
                .WithSharedMode()
                .WithRawMode()
                .Build();
            player.Init(provider);
            return player;
        }
        catch (CoreAudioException e) when (e.ErrorCode == AudioClientErrorCode.RawModeUnsupported)
        {
            Logger.Warn(e, "Raw mode is not supported with selected device - trying without.");
            // Well, retry without raw mode.
            var player = new WasapiPlayerBuilder()
                .WithDevice(device)
                .WithCategory(AudioStreamCategory.GameChat)
                .WithLatency((int)Constants.OUTPUT_LATENCY.TotalMilliseconds)
                .WithLowLatency()
                .WithEventSync()
                .WithSharedMode()
                .Build();
            player.Init(provider);
            return player;
        }
    }

    public void StartPreview()
    {
        try
        {
            MMDevice speakers = (MMDevice)_audioOutputSingleton.SelectedAudioOutput.Value;
            _buffBufferedWaveProvider =
                new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1))
                {
                    ReadFully = true,
                    DiscardOnBufferOverflow = true
                };


            var filter = new RadioFilter(_buffBufferedWaveProvider.ToSampleProvider());

            //add final volume boost to all mixed audio
            _volumeSampleProvider = new VolumeSampleProviderWithPeak(filter,
                peak => { SpeakerMax = (float)VolumeConversionHelper.ConvertFloatToDB(MathF.Abs(peak)); })
            {
                Volume = SpeakerBoost
            };

            _wasapiPlayer = BuildPlayer(speakers, _volumeSampleProvider.ToWaveProvider());
            _wasapiPlayer.Play();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting audio Output - Quitting! " + ex.Message);

            ShowOutputError("Problem Initialising Audio Output!");

            Environment.Exit(1);
        }

        try
        {
            //opus
            _encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);
            _decoder = OpusDecoder.Create(Constants.OUTPUT_SAMPLE_RATE, 1);

            var device = (MMDevice)_audioInputSingleton.SelectedAudioInput.Value;

            if (!WineDetector.IsRunningUnderWine())
            {
                try
                {
                    if (device != null)
                    {
                        device.AudioEndpointVolume.Mute = false;
                    }
                    
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, "Failed to forcibly unmute: " + ex.Message);
                }
            }

            _captureProvider = new(device, TargetWaveFormat);
            Task.Run(OnAudioPacketAvailableAsync);

            //debug wave file
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting audio Input - Quitting! " + ex.Message);
            ShowInputError();

            Environment.Exit(1);
        }
    }

    private async Task OnAudioPacketAvailableAsync()
    {
        var reader = _captureProvider.SamplePackets;
        await foreach (var samples in reader.ReadAllAsync().ConfigureAwait(false))
        {
            using (samples)
            {
                var recordAudio = GlobalSettingsStore.Instance.GetClientSettingBool(GlobalSettingsKeys.RecordAudio);
                await ProcessFrameAsync(samples.Memory).ConfigureAwait(false);
            }
        }
    }

    private void ShowInputError()
    {
        var audioInputErrorDialog = TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = "Audio Input Error",
            Heading = "\"Problem initialising Audio Input!",
            Text = "If you are using Windows 10, this could be caused by your privacy settings (make sure to allow apps to access your microphone).\nAlternatively, try a different Input device and please post your client log to the support Discord server.",
            Icon = TaskDialogIcon.Error,
            Buttons =
                {
                    new TaskDialogButton
                    {
                        Text = "OPEN PRIVACY SETTINGS",
                        Tag = 1
                    },
                    new TaskDialogButton
                    {
                        Text =  "JOIN DISCORD SERVER",
                        Tag = 2
                    },
                    new TaskDialogButton
                    {
                        Text = "CLOSE",
                        Tag = 3
                    }
                }
        });

        if (audioInputErrorDialog.Tag is int choice)
        {
            switch (choice)
            {
                case 1:
                    Process.Start(new ProcessStartInfo("ms-settings:privacy-microphone")
                    { UseShellExecute = true });
                    break;
                case 2:
                    Process.Start(new ProcessStartInfo("https://discord.gg/baw7g3t")
                    { UseShellExecute = true });
                    break;
            }
        }
    }

    private void ShowOutputError(string message)
    {
        var audioOutputErrorDialog = TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = "Audio Output Error",
            Heading = message,
            Text = "Try a different output device and please post your client log to the support Discord server.",
            Icon = TaskDialogIcon.Error,
            Buttons =
            {
                new TaskDialogButton
                {
                    Text =  "JOIN DISCORD SERVER",
                    Tag = 2
                },
                new TaskDialogButton
                {
                    Text = "CLOSE",
                    Tag = 3
                }
            }
        });

        if (audioOutputErrorDialog.Tag is int choice)
        {
            switch (choice)
            {
                case 2:
                    Process.Start(new ProcessStartInfo("https://discord.gg/baw7g3t")
                    { UseShellExecute = true });
                    break;
            }
        }
    }
    private async Task ProcessFrameAsync(Memory<float> frame)
    {
        try
        {
            var rms = VolumeConversionHelper.CalculateRMS(frame.Span);
            //convert to dB
            MicMax = (float)rms;
            //                 _buffBufferedWaveProvider.AddSamples(pcmBytes, 0, pcmBytes.Length);
            //encode as opus bytes
            //need to get framing right for opus -
            using var encoded = new PooledArray<byte>(_encoder.MaxDataBytes);
            var len = _encoder.Encode(frame.Span, encoded.Span);
            //need to get framing right for opus -
            if (len > 0)
            {
                //now decode. 120ms is absolute largest opus packet.
                using var decoded = new PooledArray<float>(_decoder.OutputSamplingRate * _decoder.OutputChannels * 120 / 1000);
                var decodedLength = _decoder.DecodeFloat(encoded.Span.Slice(0, len), decoded.Span);
                //now decode. 120ms is absolute largest opus packet.
                var decodedBytes = MemoryMarshal.AsBytes(decoded.Span.Slice(0, decodedLength));
                _buffBufferedWaveProvider.AddSamples(decodedBytes);

                //            Logger.Info($"Time: {_stopwatch.ElapsedMilliseconds} - Added samples");
            }
            else
            {
                Logger.Error(
                    $"Invalid Bytes for Encoding - {frame.Length} should be {Constants.MIC_SEGMENT_FRAMES} ");
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error encoding Opus! " + ex.Message);
        }
    }

    public void StopEncoding()
    {
        _captureProvider?.Dispose();
        _captureProvider = null;

        _wasapiPlayer?.Stop();
        _wasapiPlayer?.Dispose();
        _wasapiPlayer = null;

        _encoder?.Dispose();
        _encoder = null;

        _decoder?.Dispose();
        _decoder = null;

        _waveFile?.Flush();
        _waveFile?.Dispose();
        _waveFile = null;

        SpeakerMax = -100;
        MicMax = -100;
    }
}