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
using System.Windows.Forms;
using Application = Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Application;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

public class AudioManager : IHandle<SRClientUpdateMessage>
{
    private static WaveFormat InputWaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Constants.MIC_SAMPLE_RATE, 1);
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

    private OpusEncoder _encoder;

    private int _errorCount;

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

    private CancellationTokenSource _packetHandlerCancellationTokenSource;

    private readonly Channel<byte[]> _audioInputChannel = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = true
    });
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
        _volumeSampleProvider = new VolumeSampleProviderWithPeak(_finalMixdown,
            peak => SpeakerMax = (float)VolumeConversionHelper.ConvertFloatToDB(peak))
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
                .WithLowLatency()
                .WithEventSync()
                .WithSharedMode()
                .Build();
            player.Init(provider);
            return player;
        }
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

    private static readonly WaveFormat InpuWaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(Constants.MIC_SAMPLE_RATE, 1);

    public void InitEncoders()
    {
        //opus
        _encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);
    }


    public void InitMicInput()
    {
        _passThroughAudioProvider = new ClientAudioProvider();
        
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

    private async Task ProcessFrameAsync(Memory<float> frame, bool recordAudio)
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

    private async Task OnAudioPacketAvailableAsync()
    {
        var reader = _capture.SamplePackets;
        await foreach (var samples in reader.ReadAllAsync().ConfigureAwait(false))
        {
            using (samples)
            {
                var recordAudio = GlobalSettingsStore.Instance.GetClientSettingBool(GlobalSettingsKeys.RecordAudio);
                await ProcessFrameAsync(samples.Memory, recordAudio);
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
                foreach (var mixer in _radioMixers)
                    mixer.RemoveAllMixerInputs();

            _radioMixers = new();
            _pannedRadios = new();

            _finalMixdown?.RemoveAllMixerInputs();
            _finalMixdown = null;

            _clientsBufferedAudio.Clear();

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

            foreach (var mixer in _radioMixers) mixer.AddMixerInput(client);
        }

        client.AddClientAudioSamples(audio);
    }

    private void RemoveClientBuffer(SRClientBase srClient)
    {
        //TODO test this
        ClientAudioProvider clientAudio = null;
        _clientsBufferedAudio.TryRemove(ShortGuid.Decode(srClient.ClientGuid), out clientAudio);

        if (clientAudio == null) return;

        try
        {
            foreach (var mixer in _radioMixers) mixer.RemoveMixerInput(clientAudio);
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
        _radioMixers[sendingOn]?.PlaySoundEffectStartTransmit(enc, volume, modulation);
    }

    public void PlaySoundEffectEndTransmit(int sendingOn, float radioVolume, Modulation radioModulation)
    {
        _radioMixers[sendingOn]?.PlaySoundEffectEndTransmit(radioVolume, radioModulation);
    }
}