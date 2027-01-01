using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Recording;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Dsp;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Forms;
using Application = Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Application;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

public class AudioManager : IHandle<SRClientUpdateMessage>, ITransmissionFrameSink
{
    private const ulong AmbientOffsetHashDomain = 0xA0761D6478BD642FUL;

    private static WaveFormat InputWaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Constants.MIC_SAMPLE_RATE, 1);

    private static double GetAmbientOffset(Guid clientGuid)
    {
        // Use the top 53 hash bits (exact double significand) divided by 2^53 to get a
        // uniform [0, 1) ambient start fraction, so different sender GUIDs start at
        // different points in the loop.
        return (clientGuid.DeterministicHash(AmbientOffsetHashDomain) >> 11) *
            (1d / (1UL << 53));
    }
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly AudioInputSingleton _audioInputSingleton = AudioInputSingleton.Instance;
    private readonly AudioOutputSingleton _audioOutputSingleton = AudioOutputSingleton.Instance;

    private readonly AudioRecordingManager _audioRecordingManager = AudioRecordingManager.Instance;

    private readonly ConcurrentDictionary<Guid, ClientAudioProvider> _clientsBufferedAudio = new();

    private readonly ClientStateSingleton _clientStateSingleton = ClientStateSingleton.Instance;
    private readonly ConnectedClientsSingleton _clients = ConnectedClientsSingleton.Instance;

    private readonly GlobalSettingsStore _globalSettings = GlobalSettingsStore.Instance;
    private readonly SyncedServerSettings _serverSettings = SyncedServerSettings.Instance;

    //Stopwatch _stopwatch = new Stopwatch();

    private readonly object lockObj = new();

    private static readonly TimeSpan ClientTickErrorLogInterval = TimeSpan.FromSeconds(5);

    private OpusEncoder _encoder;

    private int _errorCount;
    private long _lastClientTickErrorLogTimestamp;

    private MixingSampleProvider _finalMixdown;

    private WasapiPlayer _micWasapiPlayer;
    private BufferedWaveProvider _micWaveOutBuffer;

    private ClientAudioProvider _passThroughAudioProvider;

    private List<PanningSampleProvider> _pannedRadios;
    private List<RadioMixingProvider> _radioMixers;

    private float _speakerBoost = 1.0f;

    //private Stopwatch _stopwatch = new();

    private UDPClientAudioProcessor _udpClientAudioProcessor;
    private IncomingVoicePacketManager _incomingVoiceManager;
    private VolumeSampleProviderWithPeak _volumeSampleProvider;

    private VoiceActivityDetector _voxDetection = new(Constants.MIC_SAMPLE_RATE, Constants.MIC_INPUT_AUDIO_LENGTH_MS);

    private CaptureProvider _capture;

    private WasapiPlayer _wasapiPlayer;

    public AudioManager()
    {
        var profileStore = _globalSettings.ProfileSettingsStore;
        profileStore.OnSettingChanged += HandleProfileSettingChanged;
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

    public void HandleProfileSettingChanged(object store, ProfileSettingsStore.SettingChangedEventArgs e)
    {
        var radioToUpdate = -1;
        switch (e.Key)
        {
            case ProfileSettingsKeys.IntercomChannel:
                radioToUpdate = 0;
                break;
            case ProfileSettingsKeys.Radio1Channel:
                radioToUpdate = 1;
                break;
            case ProfileSettingsKeys.Radio2Channel:
                radioToUpdate = 2;
                break;
            case ProfileSettingsKeys.Radio3Channel:
                radioToUpdate = 3;
                break;
            case ProfileSettingsKeys.Radio4Channel:
                radioToUpdate = 4;
                break;
            case ProfileSettingsKeys.Radio5Channel:
                radioToUpdate = 5;
                break;
            case ProfileSettingsKeys.Radio6Channel:
                radioToUpdate = 6;
                break;
            case ProfileSettingsKeys.Radio7Channel:
                radioToUpdate = 7;
                break;
            case ProfileSettingsKeys.Radio8Channel:
                radioToUpdate = 8;
                break;
            case ProfileSettingsKeys.Radio9Channel:
                radioToUpdate = 9;
                break;
            case ProfileSettingsKeys.Radio10Channel:
                radioToUpdate = 10;
                break;
        }

        if (radioToUpdate != -1 && _pannedRadios != null)
        {
            // TODO: lock/queue.
            _pannedRadios[radioToUpdate].Pan = (float)e.Value;
        }
    }

    public void InitWaveOut()
    {

        //add final volume boost to all mixed audio
        _volumeSampleProvider = new VolumeSampleProviderWithPeak(new TransmissionFrameProvider()
        {
            Inner = _finalMixdown,
            Manager = this,
        },
            peak => SpeakerMax = (float)VolumeConversionHelper.ConvertFloatToDB(MathF.Abs(peak)))
        {
            Volume = SpeakerBoost
        };

        MMDevice speakers = (MMDevice)_audioOutputSingleton.SelectedAudioOutput.Value;

        _wasapiPlayer = BuildPlayer(speakers, _volumeSampleProvider.ToWaveProvider());
        _wasapiPlayer.Play();
    }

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

    /// <summary>Throws if the device can't be used, as <see cref="StartEncoding" /> closes SRS then. Null for the default.</summary>
    public static void CheckSpeakers(MMDevice device)
    {
        BuildPlayer(device, new SilenceProvider(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 2))).Dispose();
    }

    /// <inheritdoc cref="CheckSpeakers" />
    public static void CheckMicrophone(MMDevice device)
    {
        new CaptureProvider(device, InputWaveFormat).Dispose();
    }

    private void InitMicPassthrough()
    {
        MMDevice micOutput = null;
        if (_audioOutputSingleton.SelectedMicAudioOutput.Value != null)
        {
            micOutput = (MMDevice)_audioOutputSingleton.SelectedMicAudioOutput.Value;
            _micWaveOutBuffer =
                new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1))
                {
                    ReadFully = true,
                    DiscardOnBufferOverflow = true
                };

            _micWasapiPlayer = BuildPlayer(micOutput, _micWaveOutBuffer);
            _micWasapiPlayer.Play();
        }
    }

    public void InitEncoders()
    {
        //opus
        _encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);
    }


    public void InitMicInput()
    {
        _passThroughAudioProvider = new ClientAudioProvider(GetAmbientOffset(_clientStateSingleton.Guid), _ => this);
        
        var device = (MMDevice)_audioInputSingleton.SelectedAudioInput.Value;

        _capture = new(device, InputWaveFormat);

        Task.Run(OnAudioPacketAvailableAsync);
    }

    public void StartEncoding(Guid guid, InputDeviceManager inputManager,
        IPEndPoint endPoint)
    {
        InitEncoders();

        try
        {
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
        _udpClientAudioProcessor = new UDPClientAudioProcessor(new UDPVoiceHandler(guid, endPoint), this);
        _incomingVoiceManager = new(_clients, _clientStateSingleton, _serverSettings, _globalSettings, _udpClientAudioProcessor, this);

        EventBus.Instance.SubscribeOnBackgroundThread(this);

        AudioRecordingManager.Instance.Start(ClientStateSingleton.Instance.Guid);
    }

    private float GetRadioPanning(int radioId)
    {
        ProfileSettingsKeys? settingType = null;
        switch (radioId)
        {
            case 0:
                settingType = ProfileSettingsKeys.IntercomChannel;
                break;
            case 1:
                settingType = ProfileSettingsKeys.Radio1Channel;
                break;
            case 2:
                settingType = ProfileSettingsKeys.Radio2Channel;
                break;
            case 3:
                settingType = ProfileSettingsKeys.Radio3Channel;
                break;
            case 4:
                settingType = ProfileSettingsKeys.Radio4Channel;
                break;
            case 5:
                settingType = ProfileSettingsKeys.Radio5Channel;
                break;
            case 6:
                settingType = ProfileSettingsKeys.Radio6Channel;
                break;
            case 7:
                settingType = ProfileSettingsKeys.Radio7Channel;
                break;
            case 8:
                settingType = ProfileSettingsKeys.Radio8Channel;
                break;
            case 9:
                settingType = ProfileSettingsKeys.Radio9Channel;
                break;
            case 10:
                settingType = ProfileSettingsKeys.Radio10Channel;
                break;
        }

        float balance = 0f;
        if (settingType.HasValue)
        {
            try
            {
                balance =_globalSettings.ProfileSettingsStore.GetClientSettingFloat(settingType.Value);
            }
            catch (Exception)
            {
                //ignore
            }
        }

        return balance;
    }
    

    // private WaveFileWriter _beforeWaveFile;
    // private WaveFileWriter _afterFileWriter;

    private async ValueTask ProcessFrameAsync(Memory<float> frame)
    {
        try
        {
            //ready for the buffer shortly

            //check for voice before any pre-processing
            var voice = true;

            if (_globalSettings.GetClientSettingBool(GlobalSettingsKeys.VOX))
            {
                voice = DoesFrameContainSpeech(frame.Span);
            }

            //convert to dB
            MicMax = (float)VolumeConversionHelper.CalculateRMS(frame.Span);

            //encode as opus bytes
            using var encoded = new PooledArray<byte>(_encoder.MaxDataBytes);
            var len = _encoder.Encode(frame.Span, encoded.Span);

            if (_udpClientAudioProcessor != null && len > 0)
            {
                //create copy with small buffer (client audio processor takes ownership).
                var tightEncodedBuffer = encoded.Span.Slice(0, len).ToArray();

                // Console.WriteLine("Sending: " + e.BytesRecorded);
                var clientAudio = await _udpClientAudioProcessor.SendAsync(tightEncodedBuffer, len, voice).ConfigureAwait(false);

                // _beforeWaveFile.Write(pcmBytes, 0, pcmBytes.Length);

                if (clientAudio != null)
                {
                    //todo see if we can fix the resample / opus decode
                    //send audio so play over local too
                    //as its passthrough it comes out as PCM 16
                    _passThroughAudioProvider?.AddClientAudioSamples(clientAudio);
                    _passThroughAudioProvider?.Tick(Constants.SamplesToTimeSpan(frame.Span.Length, _encoder.InputSamplingRate));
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

    private async Task OnAudioPacketAvailableAsync()
    {
        var reader = _capture.SamplePackets;
        await foreach (var samples in reader.ReadAllAsync().ConfigureAwait(false))
        {
            using (samples)
            {
                await ProcessFrameAsync(samples.Memory);
            }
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
        _finalMixdown = new(stereoWaveFormat)
        {
            ReadFully = true
        };

        _pannedRadios = new(_clientStateSingleton.DcsPlayerRadioInfo.radios.Length);
        _radioMixers = new(_clientStateSingleton.DcsPlayerRadioInfo.radios.Length);
        
        for (var i = 0; i < _clientStateSingleton.DcsPlayerRadioInfo.radios.Length; i++)
        {
            var radioMixer = new RadioMixingProvider(Constants.OutputWaveFormat, i);
            var pannedRadio = new PanningSampleProvider(radioMixer)
            {
                Pan = GetRadioPanning(i),
            };
            _radioMixers.Add(radioMixer);
            _pannedRadios.Add(pannedRadio);
           _finalMixdown.AddMixerInput(pannedRadio);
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
            _incomingVoiceManager = null;
            //Stop input handler
            _capture?.Dispose();
            _capture = null;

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

            if (_radioMixers != null)
            {
                foreach (var mixer in _radioMixers)
                {
                    using (mixer)
                    {
                        // Dispose.
                    }
                }

                _radioMixers = null;
            }
            
            _pannedRadios = null;

            _finalMixdown?.RemoveAllMixerInputs();
            _finalMixdown = null;

            foreach (var client in _clientsBufferedAudio)
            {
                using (client.Value)
                {
                    // Dispose it.
                }
            }
            _clientsBufferedAudio.Clear();

            _passThroughAudioProvider?.Dispose();
            _passThroughAudioProvider = null;

            _encoder?.Dispose();
            _encoder = null;

            _udpClientAudioProcessor?.Dispose();
            _udpClientAudioProcessor = null;

            SpeakerMax = -100;
            MicMax = -100;

            AudioRecordingManager.Instance.Stop();

            EventBus.Instance.Unsubscribe(this);
        }
    }

    public void TickClients(TimeSpan duration)
    {
        var clients = _clientsBufferedAudio;
        foreach (var client in clients)
        {
            try
            {
                client.Value.Tick(duration);
            }
            catch (Exception ex)
            {
                var now = Stopwatch.GetTimestamp();
                if (_lastClientTickErrorLogTimestamp == 0 ||
                    Stopwatch.GetElapsedTime(_lastClientTickErrorLogTimestamp, now) >= ClientTickErrorLogInterval)
                {
                    _lastClientTickErrorLogTimestamp = now;
                    Logger.Error(ex, $"Audio processing failed for client {client.Key}");
                }
            }
        }
    }

    public void AddClientAudio(ClientAudio audio)
    {
        //sort out effects!

        //16bit PCM Audio
        //TODO: Clean  - remove if we havent received audio in a while?
        // If we have recieved audio, create a new buffered audio and read it
        var client = _clientsBufferedAudio.GetOrAdd(audio.OriginalClientGuid, (guid) =>
        {
            return new ClientAudioProvider(GetAmbientOffset(guid),
                id => 0 <= id && id < _radioMixers.Count ? _radioMixers[id] : null);
        });

        client.AddClientAudioSamples(audio);
    }

    private void RemoveClientBuffer(SRClientBase srClient)
    {
        //TODO test this
        if (ShortGuid.TryDecode(srClient.ClientGuid, out var guid) && _clientsBufferedAudio.TryRemove(guid, out var client))
        {
            using (client)
            {
                // Dispose it.
            }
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

    public void AddTransmissionFrame(TransmissionFrame frame)
    {
        using (frame)
        {
            var audioSpan = frame.Audio.Span;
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
            var recordAudio = GlobalSettingsStore.Instance.GetClientSettingBool(GlobalSettingsKeys.RecordAudio);
            if (recordAudio)
            {
                _audioRecordingManager.AppendPlayerAudio(audioSpan, frame.Receiver.ReceivedRadio);
            }
        }
    }
}