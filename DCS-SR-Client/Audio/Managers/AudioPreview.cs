using System;
using System.Collections.Generic;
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
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Utility;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

internal class AudioPreview
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private readonly AudioInputSingleton _audioInputSingleton = AudioInputSingleton.Instance;
    private readonly AudioOutputSingleton _audioOutputSingleton = AudioOutputSingleton.Instance;

    private short[] _bufferedInput = new short[Constants.MIC_SEGMENT_FRAMES];
    private int _bufferedCount = 0;
    private readonly object lockob = new();
    private BufferedWaveProvider _buffBufferedWaveProvider;
    private OpusDecoder _decoder;
    private OpusEncoder _encoder;
    private BufferedWaveProvider _playBuffer;

    private float _speakerBoost = 1.0f;

    private SpeexProcessor _speex;
    //private readonly CircularBuffer _circularBuffer = new CircularBuffer();

    private VolumeSampleProviderWithPeak _volumeSampleProvider;

    private WasapiRecorder _wasapiRecorder;

    private WaveFileWriter _waveFile;
    private SRSWasapiOut _waveOut;

    public float MicBoost { get; set; } = 1.0f;

    public bool IsPreviewing => _waveOut != null;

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

    public void StartPreview(bool windowsN)
    {
        try
        {
            MMDevice speakers = null;
            if (_audioOutputSingleton.SelectedAudioOutput.Value == null)
                speakers = SRSWasapiOut.GetDefaultAudioEndpoint();
            else
                speakers = (MMDevice)_audioOutputSingleton.SelectedAudioOutput.Value;

            _waveOut = new SRSWasapiOut(speakers, AudioClientShareMode.Shared, true, 80, windowsN);

            _buffBufferedWaveProvider =
                new BufferedWaveProvider(new WaveFormat(Constants.OUTPUT_SAMPLE_RATE, 16, 1));
            _buffBufferedWaveProvider.ReadFully = true;
            _buffBufferedWaveProvider.DiscardOnBufferOverflow = true;

            var filter = new RadioFilter(_buffBufferedWaveProvider.ToSampleProvider());

            //add final volume boost to all mixed audio
            _volumeSampleProvider = new VolumeSampleProviderWithPeak(filter,
                peak => { SpeakerMax = (float)VolumeConversionHelper.ConvertFloatToDB(peak); });
            _volumeSampleProvider.Volume = SpeakerBoost;

            if (speakers.CreateAudioClient().MixFormat.Channels == 1)
            {
                if (_volumeSampleProvider.WaveFormat.Channels == 2)
                    _waveOut.Init(_volumeSampleProvider.ToMono());
                else
                    //already mono
                    _waveOut.Init(_volumeSampleProvider);
            }
            else
            {
                if (_volumeSampleProvider.WaveFormat.Channels == 1)
                    _waveOut.Init(_volumeSampleProvider.ToStereo());
                else
                    //already stereo
                    _waveOut.Init(_volumeSampleProvider);
            }

            _waveOut.Play();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting audio Output - Quitting! " + ex.Message);

            ShowOutputError("Problem Initialising Audio Output!");

            Environment.Exit(1);
        }

        try
        {
            _speex = new SpeexProcessor(Constants.MIC_SEGMENT_FRAMES, Constants.MIC_SAMPLE_RATE);
            //opus
            _encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);
            _encoder.ForwardErrorCorrection = false;
            _decoder = OpusDecoder.Create(Constants.OUTPUT_SAMPLE_RATE, 1);
            _decoder.ForwardErrorCorrection = false;
            _decoder.MaxDataBytes = Constants.OUTPUT_SAMPLE_RATE * 4;

            var device = (MMDevice)_audioInputSingleton.SelectedAudioInput.Value;

            if (device == null) device = WasapiCapture.GetDefaultCaptureDevice();

            if (!WineDetector.IsRunningUnderWine())
            {
                try
                {
                    device.AudioEndpointVolume.Mute = false;
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, "Failed to forcibly unmute: " + ex.Message);
                }
            }

            _wasapiRecorder = new WasapiRecorderBuilder()
                .WithDevice(device)
                .WithLowLatency()
                .WithCommunicationsMode()
                .WithSharedMode()
                .WithEventSync()
                .WithFormat(new WaveFormat(Constants.MIC_SAMPLE_RATE, 16, 1))
                .Build();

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

        var asShort = MemoryMarshal.Cast<byte, short>(buffer);

        // https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiorenderclient-releasebuffer
        // Treat as pure silence, ignore the values in the packet.
        var forceSilence = (flags & AudioClientBufferFlags.Silent) != 0;

        // We need to copy to an intermediate buffer, since the input one is RO.
        while (!asShort.IsEmpty)
        {
            var samplesToCopy = Math.Min(_bufferedInput.Length - _bufferedCount, asShort.Length);
            var destinationSpan = _bufferedInput.AsSpan(_bufferedCount, samplesToCopy);
            if (!forceSilence)
            {
                asShort.Slice(0, samplesToCopy).CopyTo(destinationSpan);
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
            asShort = asShort.Slice(samplesToCopy);
        }
    }

    private void ProcessFrame(Span<short> frame)
    {
        try
        {
            //process with Speex
            _speex.Process(frame);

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
                var decoded = new PooledArray<short>(_decoder.OutputSamplingRate * _decoder.OutputChannels * 120 / 1000);
                var decodedLength = _decoder.Decode(encoded.Span.Slice(0, len), decoded.Span);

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

            _waveOut?.Dispose();
            _waveOut = null;

            _playBuffer?.ClearBuffer();
            _playBuffer = null;

            _encoder?.Dispose();
            _encoder = null;

            _decoder?.Dispose();
            _decoder = null;

            _playBuffer?.ClearBuffer();
            _playBuffer = null;

            _speex?.Dispose();
            _speex = null;

            _waveFile?.Flush();
            _waveFile?.Dispose();
            _waveFile = null;

            SpeakerMax = -100;
            MicMax = -100;
        }
    }
}