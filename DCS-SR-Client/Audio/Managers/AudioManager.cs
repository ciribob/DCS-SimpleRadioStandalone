using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Recording;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Effects;
using NAudio.Wave;
using NLog;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Application = Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Application;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

public class AudioManager : IHandle<SRClientUpdateMessage>
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly AudioInputSingleton _audioInputSingleton = AudioInputSingleton.Instance;
    private readonly AudioOutputSingleton _audioOutputSingleton = AudioOutputSingleton.Instance;

    private readonly AudioRecordingManager _audioRecordingManager = AudioRecordingManager.Instance;

    private readonly ConcurrentDictionary<string, ClientAudioProvider> _clientsBufferedAudio = new();

    private readonly ClientStateSingleton _clientStateSingleton = ClientStateSingleton.Instance;

    private readonly GlobalSettingsStore _globalSettings = GlobalSettingsStore.Instance;

    private readonly string _guid;

    private readonly float[] _bufferedInput = new float[Constants.MIC_SEGMENT_FRAMES];
    private int _bufferedCount = 0;

    //Stopwatch _stopwatch = new Stopwatch();

    private readonly object lockObj = new();

    private OpusEncoder _encoder;

    private int _errorCount;

    private SRSMixingSampleProvider _finalMixdown;

    private WasapiPlayer _micWasapiPlayer;
    private BufferedWaveProvider _micWaveOutBuffer;

    private ClientAudioProvider _passThroughAudioProvider;

    private List<RadioMixingProvider> _radioMixingProvider;

    private float _speakerBoost = 1.0f;
    private NoiseSuppressionEffect _denoiser = new();

    //private Stopwatch _stopwatch = new();

    private UDPClientAudioProcessor _udpClientAudioProcessor;
    private UDPVoiceHandler _udpVoiceHandler;
    private VolumeSampleProviderWithPeak _volumeSampleProvider;

    private VoiceActivityDetector _voxDetection = new(Constants.MIC_SAMPLE_RATE, Constants.MIC_INPUT_AUDIO_LENGTH_MS);

    private WasapiRecorder _wasapiRecorder;

    private WasapiPlayer _wasapiPlayer;

    public AudioManager()
    {
        _guid = ClientStateSingleton.Instance.ShortGUID;
    }

    public float MicMax { get; set; } = -100;
    public float SpeakerMax { get; set; } = -100;

    public float SpeakerBoost
    {
        get => _speakerBoost;
        set
        {
            _speakerBoost = value;
            if (_volumeSampleProvider != null) _volumeSampleProvider.Volume = value;
        }
    }

    public Task HandleAsync(SRClientUpdateMessage message, CancellationToken cancellationToken)
    {
        if (!message.Connected) RemoveClientBuffer(message.SrClient);

        return Task.CompletedTask;
    }

    public void InitWaveOut()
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

        //add final volume boost to all mixed audio
        _volumeSampleProvider = new VolumeSampleProviderWithPeak(_finalMixdown,
            peak => SpeakerMax = (float)VolumeConversionHelper.ConvertFloatToDB(peak))
        {
            Volume = SpeakerBoost
        };

        _wasapiPlayer.Init(_volumeSampleProvider);
        _wasapiPlayer.Play();
    }

    private void InitMicPassthrough()
    {
        MMDevice micOutput = null;
        if (_audioOutputSingleton.SelectedMicAudioOutput.Value != null)
        {
            micOutput = (MMDevice)_audioOutputSingleton.SelectedMicAudioOutput.Value;

            _micWasapiPlayer = new WasapiPlayerBuilder()
                .WithDevice(micOutput)
                .WithCategory(AudioStreamCategory.GameChat)
                .WithLowLatency()
                .WithEventSync()
                .WithSharedMode()
                .WithRawMode()
                .Build();

            _micWaveOutBuffer =
                new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1))
                {
                    ReadFully = true,
                    DiscardOnBufferOverflow = true
                };


            _micWasapiPlayer.Init(_micWaveOutBuffer);

            _micWasapiPlayer.Play();
        }
    }

    private static readonly WaveFormat InpuWaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(Constants.MIC_SAMPLE_RATE, 1);

    public void InitEncoders()
    {
        //opus
        _encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);

        _denoiser.Reset();
        _denoiser.Configure(InpuWaveFormat);
    }


    public void InitMicInput()
    {
        _passThroughAudioProvider = new ClientAudioProvider();
        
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
                .WithFormat(InpuWaveFormat)
                .Build();

        _bufferedCount = 0;
        _bufferedInput.AsSpan().Clear();

        _wasapiRecorder.DataAvailable += WasapiCaptureOnDataAvailable;
        _wasapiRecorder.RecordingStopped += WasapiCaptureOnRecordingStopped;

        _wasapiRecorder.StartRecording();
    }

    public void StartEncoding(string guid, InputDeviceManager inputManager,
        IPEndPoint endPoint)
    {
        InitEncoders();

        try
        {
            _bufferedCount = 0;
            _bufferedInput.AsSpan().Clear();

            InitMixers();

            //Audio manager should start / stop and cleanup based on connection successfull and disconnect
            //Should use listeners to synchronise all the state
            InitWaveOut();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting audio Output - Quitting! " + ex.Message);
            ShowOutputError("Problem Initialising Audio Output!");
            Environment.Exit(1);
        }

        try
        {
            InitMicPassthrough();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting mic audio Output - Quitting! " + ex.Message);

            ShowOutputError("Problem Initialising Mic Audio Output!");
            Environment.Exit(1);
        }

        if (_audioInputSingleton.MicrophoneAvailable)
            try
            {
                InitMicInput();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error starting audio Input - Quitting! " + ex.Message);

                ShowInputError("Problem initialising Audio Input!");

                Environment.Exit(1);
            }

        InitVox();

        //Start UDP handler
        _udpVoiceHandler =
            new UDPVoiceHandler(guid, endPoint);
        

        _udpClientAudioProcessor = new UDPClientAudioProcessor(_udpVoiceHandler, this, guid);

        _udpVoiceHandler.Connect();
        _udpClientAudioProcessor.Start();

        EventBus.Instance.SubscribeOnBackgroundThread(this);

        AudioRecordingManager.Instance.Start(ClientStateSingleton.Instance.ShortGUID);
    }


    private void WasapiCaptureOnRecordingStopped(object sender, StoppedEventArgs e)
    {
        Logger.Info("Recording Stopped");
    }
    // private WaveFileWriter _beforeWaveFile;
    // private WaveFileWriter _afterFileWriter;

    private void ProcessFrame(Span<float> frame, bool recordAudio)
    {
        try
        {
            //ready for the buffer shortly

            //check for voice before any pre-processing
            var voice = true;

            if (_globalSettings.GetClientSettingBool(GlobalSettingsKeys.VOX))
            {
                voice = DoesFrameContainSpeech(frame);
            }

            _denoiser.Bypass = !_globalSettings.GetClientSettingBool(GlobalSettingsKeys.Denoise);
            _denoiser.Process(frame);

            //convert to dB
            MicMax = (float)VolumeConversionHelper.CalculateRMS(frame);

            //encode as opus bytes
            var encoded = new PooledArray<byte>(_encoder.MaxDataBytes);
            var len = _encoder.Encode(frame, encoded.Span);

            if (_udpVoiceHandler != null && len > 0)
            {
                //create copy with small buffer (client audio processor takes ownership).
                var tightEncodedBuffer = encoded.Span.Slice(0, len).ToArray();

                // Console.WriteLine("Sending: " + e.BytesRecorded);
                var clientAudio = _udpClientAudioProcessor?.Send(tightEncodedBuffer, len, voice);

                // _beforeWaveFile.Write(pcmBytes, 0, pcmBytes.Length);

                if (clientAudio != null)
                {
                    //todo see if we can fix the resample / opus decode
                    //send audio so play over local too
                    //as its passthrough it comes out as PCM 16
                    var samplesAdded = _passThroughAudioProvider?.AddClientAudioSamples(clientAudio);

                    var segment = _passThroughAudioProvider?.Read(clientAudio.ReceivedRadio, samplesAdded.GetValueOrDefault(0));

                    if (segment != null)
                    {
                        var audioSpan = segment.Audio.AsSpan();
                        // passthrough, run without transforms.
                        if (_micWaveOutBuffer != null && _micWasapiPlayer != null)
                        {
                            //now its a processed Mono audio
                            var audioSpanBytes = MemoryMarshal.AsBytes(audioSpan);

                            //_beforeWaveFile?.WriteSamples(jitterBufferAudio.Audio,0,jitterBufferAudio.Audio.Length);
                            //_beforeWaveFile?.Write(pcm32, 0, pcm32.Length);
                            //_beforeWaveFile?.Flush();

                            _micWaveOutBuffer.AddSamples(audioSpanBytes);
                        }

                        //TODO fix this as we're only recording our own audio if passthrough is enabled?
                        if (recordAudio)
                        {
                            _audioRecordingManager.AppendPlayerAudio(segment.Audio, audioSpan.Length, clientAudio.ReceivedRadio);
                        }
                    }
                }
            }
            else
            {
                Logger.Error(
                    $"Invalid Bytes for Encoding - {frame.Length} should be {Constants.MIC_SEGMENT_FRAMES} ");
            }

            _errorCount = 0;
        }
        catch (Exception ex)
        {
            _errorCount++;
            if (_errorCount < 10)
                Logger.Error(ex, "Error encoding Opus! " + ex.Message);
            else if (_errorCount == 10) Logger.Error(ex, "Final Log of Error encoding Opus! " + ex.Message);
        }
    }

    private void WasapiCaptureOnDataAvailable(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        var asSamples = MemoryMarshal.Cast<byte, float>(buffer);

        // https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiorenderclient-releasebuffer
        // Treat as pure silence, ignore the values in the packet.
        var forceSilence = (flags & AudioClientBufferFlags.Silent) != 0;

        // We need to copy to an intermediate buffer, since the input one is RO.
        var recordAudio = GlobalSettingsStore.Instance.GetClientSettingBool(GlobalSettingsKeys.RecordAudio);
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
                ProcessFrame(_bufferedInput, recordAudio);
                _bufferedCount = 0;
            }

            // Advance to the next slice to process.
            asSamples = asSamples.Slice(samplesToCopy);
        }
    }

    private void ShowInputError(string message)
    {
        var audioInputErrorDialog = TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = "Audio Input Error",
            Heading = message,
            Text = $"If you are using Windows 10 or above, this could be caused by your privacy settings (make sure to allow apps to access your microphone)." +
                $"\nAlternatively, try a different Input device and please post your client log to the support Discord server.",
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

    private void InitMixers()
    {
        var stereoWaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 2);
        _finalMixdown =
            new SRSMixingSampleProvider(stereoWaveFormat);
        _finalMixdown.ReadFully = true;

        _radioMixingProvider = new List<RadioMixingProvider>();
        for (var i = 0; i < _clientStateSingleton.DcsPlayerRadioInfo.radios.Length; i++)
        {
            var mix = new RadioMixingProvider(stereoWaveFormat, i);
            _radioMixingProvider.Add(mix);
            _finalMixdown.AddMixerInput(mix);
        }
    }

    private void InitVox()
    {
        _voxDetection.Reset();
    }

    public void StopEncoding()
    {
        lock (lockObj)
        {
            //Stop input handler
            _udpClientAudioProcessor?.Stop();
            _udpClientAudioProcessor = null;

            _wasapiRecorder?.StopRecording();
            _wasapiRecorder?.Dispose();
            _wasapiRecorder = null;

            //Debug Wav
            // _afterFileWriter?.Close();
            // _afterFileWriter?.Dispose();
            // _beforeWaveFile?.Close();
            // _beforeWaveFile?.Dispose();

            _wasapiPlayer?.Stop();
            _wasapiPlayer?.Dispose();
            _wasapiPlayer = null;

            _micWasapiPlayer?.Stop();
            _micWasapiPlayer?.Dispose();
            _micWasapiPlayer = null;

            _volumeSampleProvider = null;

            if (_radioMixingProvider != null)
                foreach (var mixer in _radioMixingProvider)
                    mixer.RemoveAllMixerInputs();

            _radioMixingProvider = new List<RadioMixingProvider>();

            _finalMixdown?.RemoveAllMixerInputs();
            _finalMixdown = null;

            _clientsBufferedAudio.Clear();

            _encoder?.Dispose();
            _encoder = null;

            _udpVoiceHandler?.RequestStop();
            _udpVoiceHandler = null;

            SpeakerMax = -100;
            MicMax = -100;

            AudioRecordingManager.Instance.Stop();

            EventBus.Instance.Unsubscribe(this);
        }
    }

    public void AddClientAudio(ClientAudio audio)
    {
        //sort out effects!

        //16bit PCM Audio
        //TODO: Clean  - remove if we havent received audio in a while?
        // If we have recieved audio, create a new buffered audio and read it
        ClientAudioProvider client = null;
        if (_clientsBufferedAudio.TryGetValue(audio.OriginalClientGuid, out var value))
        {
            client = value;
        }
        else
        {
            client = new ClientAudioProvider();
            _clientsBufferedAudio[audio.OriginalClientGuid] = client;

            foreach (var mixer in _radioMixingProvider) mixer.AddMixerInput(client);
        }

        client.AddClientAudioSamples(audio);
    }

    private void RemoveClientBuffer(SRClientBase srClient)
    {
        //TODO test this
        ClientAudioProvider clientAudio = null;
        _clientsBufferedAudio.TryRemove(srClient.ClientGuid, out clientAudio);

        if (clientAudio == null) return;

        try
        {
            foreach (var mixer in _radioMixingProvider) mixer.RemoveMixerInput(clientAudio);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error removing client input");
        }
    }

    private bool DoesFrameContainSpeech(ReadOnlySpan<float> audioFrame)
    {
        // NAudio VAD works in dbFS - needs to translate relative to the floor.
        var thresholdDb = (float)_globalSettings.GetClientSettingDouble(GlobalSettingsKeys.VOXMinimumDB);
        _voxDetection.ThresholdDb = thresholdDb - _voxDetection.NoiseFloorDb;

        foreach (var sample in audioFrame)
        {
            _voxDetection.Process(sample);
        }

        return _voxDetection.IsVoiceActive;
    }

    public void PlaySoundEffectStartTransmit(int sendingOn, bool enc, float volume, Modulation modulation)
    {
        _radioMixingProvider[sendingOn]?.PlaySoundEffectStartTransmit(enc, volume, modulation);
    }

    public void PlaySoundEffectEndTransmit(int sendingOn, float radioVolume, Modulation radioModulation)
    {
        _radioMixingProvider[sendingOn]?.PlaySoundEffectEndTransmit(radioVolume, radioModulation);
    }
}