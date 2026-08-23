using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Recording;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.CoreAudioApi;
using NAudio.Utils;
using NAudio.Wave;
using NLog;
using WebRtcVadSharp;
using Application = Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Application;
using LogManager = NLog.LogManager;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Utility;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;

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

    private readonly short[] _bufferedInput = new short[Constants.MIC_SEGMENT_FRAMES];
    private int _bufferedCount = 0;

    //Stopwatch _stopwatch = new Stopwatch();

    private readonly object lockObj = new();

    //MIC SEGMENT FRAMES IS SHORTS not bytes - which is two bytes
    //however we only want half of a frame IN BYTES not short - so its MIC_SEGMENT_FRAMES *2 (for bytes) then / 2 for bytes again
    //declare here to save on garbage collection
    private readonly byte[] tempBuffer20ms = new byte[Constants.MIC_SEGMENT_FRAMES * 2];

    private readonly bool windowsN;

    private OpusEncoder _encoder;

    private int _errorCount;

    private SRSMixingSampleProvider _finalMixdown;

    private SRSWasapiOut _micWaveOut;
    private BufferedWaveProvider _micWaveOutBuffer;

    private ClientAudioProvider _passThroughAudioProvider;

    private List<RadioMixingProvider> _radioMixingProvider;
    private EventDrivenResampler _resampler;

    private float _speakerBoost = 1.0f;
    private SpeexProcessor _speex;

    //private Stopwatch _stopwatch = new();

    private UDPClientAudioProcessor _udpClientAudioProcessor;
    private UDPVoiceHandler _udpVoiceHandler;
    private VolumeSampleProviderWithPeak _volumeSampleProvider;

    private WebRtcVad _voxDetection;

    private WasapiRecorder _wasapiRecorder;

    private SRSWasapiOut _waveOut;

    public AudioManager(bool windowsN)
    {
        this.windowsN = windowsN;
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
        MMDevice speakers = null;
        if (_audioOutputSingleton.SelectedAudioOutput.Value == null)
            speakers = SRSWasapiOut.GetDefaultAudioEndpoint();
        else
            speakers = (MMDevice)_audioOutputSingleton.SelectedAudioOutput.Value;

        _waveOut = new SRSWasapiOut(speakers, AudioClientShareMode.Shared, true, 40, windowsN);

        //add final volume boost to all mixed audio
        _volumeSampleProvider = new VolumeSampleProviderWithPeak(_finalMixdown,
            peak => SpeakerMax = (float)VolumeConversionHelper.ConvertFloatToDB(peak));
        _volumeSampleProvider.Volume = SpeakerBoost;

        if (speakers.AudioClient.MixFormat.Channels == 1)
        {
            _waveOut.Init(_volumeSampleProvider.ToMono());
        }
        else
        {
            _waveOut.Init(_volumeSampleProvider.ToStereo());
        }

        _waveOut.Play();
    }

    private void InitMicPassthrough()
    {
        MMDevice micOutput = null;
        if (_audioOutputSingleton.SelectedMicAudioOutput.Value != null)
        {
            micOutput = (MMDevice)_audioOutputSingleton.SelectedMicAudioOutput.Value;

            _micWaveOut = new SRSWasapiOut(micOutput, AudioClientShareMode.Shared, true, 40, windowsN);

            _micWaveOutBuffer =
                new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1));
            _micWaveOutBuffer.ReadFully = true;
            _micWaveOutBuffer.DiscardOnBufferOverflow = true;

            var sampleProvider = _micWaveOutBuffer.ToSampleProvider();

            if (micOutput.AudioClient.MixFormat.Channels == 1)
            {
                if (sampleProvider.WaveFormat.Channels == 2)
                    _micWaveOut.Init(sampleProvider.ToMono());
                else
                    //already mono
                    _micWaveOut.Init(sampleProvider);
            }
            else
            {
                if (sampleProvider.WaveFormat.Channels == 1)
                    _micWaveOut.Init(sampleProvider.ToStereo());
                else
                    //already stereo
                    _micWaveOut.Init(sampleProvider);
            }

            _micWaveOut.Play();
        }
    }

    public void InitEncodersSpeex()
    {
        //opus
        _encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);
        _encoder.ForwardErrorCorrection = false;

        //speex
        _speex = new SpeexProcessor(Constants.MIC_SEGMENT_FRAMES, Constants.MIC_SAMPLE_RATE);
    }


    public void InitMicInput()
    {
        _passThroughAudioProvider = new ClientAudioProvider();
        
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

        _wasapiRecorder.StartRecording();
    }

    public void StartEncoding(string guid, InputDeviceManager inputManager,
        IPEndPoint endPoint)
    {
        InitEncodersSpeex();

        try
        {
            _bufferedCount = 0;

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

    private void ProcessFrame(Span<short> frame, bool recordAudio)
    {
        try
        {
            //ready for the buffer shortly

            //check for voice before any pre-processing
            var voice = true;

            if (_globalSettings.GetClientSettingBool(GlobalSettingsKeys.VOX))
            {
                voice = DoesFrameContainSpeech(_bufferedInput);
            }

            //process with Speex
            _speex.Process(_bufferedInput);

            //convert to dB
            MicMax = (float)VolumeConversionHelper.CalculateRMS(_bufferedInput);

            //encode as opus bytes
            var encoded = new PooledArray<byte>(_encoder.MaxDataBytes);
            var len = _encoder.Encode(_bufferedInput, encoded.Span);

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
                        if (_micWaveOutBuffer != null && _micWaveOut != null)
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
                    $"Invalid Bytes for Encoding - {_bufferedInput.Length} should be {Constants.MIC_SEGMENT_FRAMES} ");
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
        var asShort = MemoryMarshal.Cast<byte, short>(buffer);

        // https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiorenderclient-releasebuffer
        // Treat as pure silence, ignore the values in the packet.
        var forceSilence = (flags & AudioClientBufferFlags.Silent) != 0;

        // We need to copy to an intermediate buffer, since the input one is RO.
        var recordAudio = GlobalSettingsStore.Instance.GetClientSettingBool(GlobalSettingsKeys.RecordAudio);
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
                ProcessFrame(_bufferedInput, recordAudio);
                _bufferedCount = 0;
            }

            // Advance to the next slice to process.
            asShort = asShort.Slice(samplesToCopy);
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
        _voxDetection?.Dispose();
        _voxDetection = null;

        _voxDetection = new WebRtcVad
        {
            SampleRate = SampleRate.Is16kHz,
            FrameLength = FrameLength.Is20ms,
            OperatingMode = (OperatingMode)_globalSettings.GetClientSettingInt(GlobalSettingsKeys.VOXMode)
        };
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

            _voxDetection?.Dispose();
            _voxDetection = null;

            _resampler = null;

            //Debug Wav
            // _afterFileWriter?.Close();
            // _afterFileWriter?.Dispose();
            // _beforeWaveFile?.Close();
            // _beforeWaveFile?.Dispose();

            _waveOut?.Stop();
            _waveOut?.Dispose();
            _waveOut = null;

            _micWaveOut?.Stop();
            _micWaveOut?.Dispose();
            _micWaveOut = null;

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

            _speex?.Dispose();
            _speex = null;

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

    private bool DoesFrameContainSpeech(ReadOnlySpan<short> audioFrame)
    {
        var mode = (OperatingMode)_globalSettings.GetClientSettingInt(GlobalSettingsKeys.VOXMode);

        if (_voxDetection.OperatingMode != mode)
        {
            InitVox();
        }

        //frame size is 40 - this only supports 20
        var asBytes = MemoryMarshal.Cast<short, byte>(audioFrame);
        asBytes.Slice(0, tempBuffer20ms.Length).CopyTo(tempBuffer20ms);

        var voice = _voxDetection.HasSpeech(tempBuffer20ms);

        if (!voice)
        {
            // Move on to the second half is no speech was found in the first part.
            asBytes.Slice(tempBuffer20ms.Length, tempBuffer20ms.Length).CopyTo(tempBuffer20ms);
            voice = _voxDetection.HasSpeech(tempBuffer20ms);
        }

        if (voice)
        {
            //calculate the RMS and see if we're over it
            //voice run first as it ignores background hums very well
            var rms = VolumeConversionHelper.CalculateRMS(audioFrame);
            var min = _globalSettings.GetClientSettingDouble(GlobalSettingsKeys.VOXMinimumDB);

            return rms > min;
        }

        //no voice so dont bother with RMS
        return false;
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