using System;
using System.Diagnostics;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NLog;
using Application = Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Application;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using NAudio.Effects;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

internal class AudioPreview
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private readonly AudioInputSingleton _audioInputSingleton = AudioInputSingleton.Instance;
    private readonly AudioOutputSingleton _audioOutputSingleton = AudioOutputSingleton.Instance;

    private readonly WaveFormat TargetWaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(Constants.MIC_SAMPLE_RATE, 1);

    private readonly float[] _bufferedInput = new float[Constants.MIC_SEGMENT_FRAMES];
    private int _bufferedCount = 0;
    private readonly object lockob = new();

    private BufferedWaveProvider _buffBufferedWaveProvider;
    private OpusDecoder _decoder;
    private OpusEncoder _encoder;

    private float _speakerBoost = 1.0f;

    private NoiseSuppressionEffect denoiser = new();
    //private readonly CircularBuffer _circularBuffer = new CircularBuffer();

    private VolumeSampleProviderWithPeak _volumeSampleProvider;

    private WasapiRecorder _wasapiRecorder;

    private WaveFileWriter _waveFile;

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

    public void StartPreview()
    {
        try
        {
            MMDevice speakers = (MMDevice)_audioOutputSingleton.SelectedAudioOutput.Value;

            _wasapiPlayer = new WasapiPlayerBuilder()
                .WithDevice(speakers)
                .WithCategory(AudioStreamCategory.GameChat)
                .WithLowLatency()
                .WithEventSync()
                .WithSharedMode()
                .WithRawMode()
                .Build();

            _buffBufferedWaveProvider =
                new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1))
                {
                    ReadFully = true,
                    DiscardOnBufferOverflow = true
                };
            

            var filter = new RadioFilter(_buffBufferedWaveProvider.ToSampleProvider());

            //add final volume boost to all mixed audio
            _volumeSampleProvider = new VolumeSampleProviderWithPeak(filter,
                peak => { SpeakerMax = (float)VolumeConversionHelper.ConvertFloatToDB(peak); })
            {
                Volume = SpeakerBoost
            };

            _wasapiPlayer.Init(_volumeSampleProvider);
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
            _decoder.MaxDataBytes = Constants.OUTPUT_SAMPLE_RATE * 4;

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

            _wasapiRecorder = new WasapiRecorderBuilder()
                .WithDevice(device) // null is routed to default.
                .WithLowLatency()
                .WithCommunicationsMode()
                .WithSharedMode()
                .WithEventSync()
                .WithFormat(TargetWaveFormat)
                .Build();

            Logger.Info($"Recorder format: {_wasapiRecorder.WaveFormat}");

            denoiser.Configure(TargetWaveFormat);
            denoiser.Reset();

            _bufferedCount = 0;
            _bufferedInput.AsSpan().Clear();

            _wasapiRecorder.DataAvailable += WasapiCaptureOnDataAvailable;
            _wasapiRecorder.RecordingStopped += WasapiCaptureOnRecordingStopped;

            //debug wave file
            //      _waveFile = new WaveFileWriter(@"C:\Temp\Test-Preview.wav", new WaveFormat(AudioManager.INPUT_SAMPLE_RATE, 16, 1));

            _wasapiRecorder.StartRecording();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting audio Input - Quitting! " + ex.Message);
            ShowInputError();

            Environment.Exit(1);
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

    private void WasapiCaptureOnRecordingStopped(object sender, StoppedEventArgs e)
    {
        Logger.Error("Recording Stopped");
    }

    //Stopwatch _stopwatch = new Stopwatch();

    private void WasapiCaptureOnDataAvailable(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        var asSamples = MemoryMarshal.Cast<byte, float>(buffer);

        // https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiorenderclient-releasebuffer
        // Treat as pure silence, ignore the values in the packet.
        var forceSilence = (flags & AudioClientBufferFlags.Silent) != 0;

        // We need to copy to an intermediate buffer, since the input one is RO.
        
        while (!asSamples.IsEmpty)
        {
            var samplesToCopy = Math.Min(_bufferedInput.Length - _bufferedCount, asSamples.Length);
            var destinationSpan = _bufferedInput.AsSpan(_bufferedCount, samplesToCopy);
            if (!forceSilence)
            {
                asSamples.Slice(0, samplesToCopy).CopyTo(destinationSpan);
            }
            else
            {
                destinationSpan.Clear();
            }

            _bufferedCount += samplesToCopy;
            if (_bufferedCount == _bufferedInput.Length)
            {
                ProcessFrame(_bufferedInput);
                _bufferedCount = 0;
            }

            // Advance to the next slice to process.
            asSamples = asSamples.Slice(samplesToCopy);
        }
    }

    private void ProcessFrame(Span<float> frame)
    {
        try
        {
            denoiser.Bypass = !GlobalSettingsStore.Instance.GetClientSettingBool(GlobalSettingsKeys.Denoise);
            denoiser.Process(frame);

            var rms = VolumeConversionHelper.CalculateRMS(frame);

            //convert to dB
            MicMax = (float)rms;
            //                 _buffBufferedWaveProvider.AddSamples(pcmBytes, 0, pcmBytes.Length);
            //encode as opus bytes
            //need to get framing right for opus -
            var encoded = new PooledArray<byte>(_encoder.MaxDataBytes);
            var len = _encoder.Encode(frame, encoded.Span);

            if (len > 0)
            {
                //now decode. 120ms is absolute largest opus packet.
                var decoded = new PooledArray<float>(_decoder.OutputSamplingRate * _decoder.OutputChannels * 120 / 1000);
                var decodedLength = _decoder.DecodeFloat(encoded.Span.Slice(0, len), decoded.Span);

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
        lock (lockob)
        {
            _wasapiRecorder?.StopRecording();
            _wasapiRecorder?.Dispose();
            _wasapiRecorder = null;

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
}