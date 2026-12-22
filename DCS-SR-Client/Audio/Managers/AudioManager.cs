using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NLog;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

/// <summary>
///     Connects a <see cref="VoiceClient" /> to the Windows audio devices the player has chosen. Everything about voice that
///     isn't Windows is in there.
/// </summary>
public class AudioManager : IHandle<SRClientUpdateMessage>
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly AudioInputSingleton _audioInputSingleton = AudioInputSingleton.Instance;
    private readonly AudioOutputSingleton _audioOutputSingleton = AudioOutputSingleton.Instance;
    private readonly object _lock = new();
    private readonly bool _windowsN;

    private WebRtcVoiceDetector _detector;
    private byte[] _micOutputBytes = [];
    private SRSWasapiOut _micWaveOut;
    private BufferedWaveProvider _micWaveOutBuffer;
    private EventDrivenResampler _resampler;
    private float _speakerBoost = 1.0f;
    private VoiceClient _voice;
    private WasapiCapture _wasapiCapture;
    private SRSWasapiOut _waveOut;

    public AudioManager(bool windowsN)
    {
        _windowsN = windowsN;
    }

    public float MicMax => _voice?.Microphone.Level ?? -100;
    public float SpeakerMax => _voice?.Mixer.Level ?? -100;

    public float SpeakerBoost
    {
        get => _speakerBoost;
        set
        {
            _speakerBoost = value;
            if (_voice is { } voice) voice.Mixer.Boost = value;
        }
    }

    public Task HandleAsync(SRClientUpdateMessage message, CancellationToken cancellationToken)
    {
        if (!message.Connected) _voice?.Mixer.RemoveSender(message.SrClient.ClientGuid);

        return Task.CompletedTask;
    }

    public void StartEncoding(IPEndPoint endPoint)
    {
        _detector = new WebRtcVoiceDetector();
        var voice = new VoiceClient(CurrentClient.Session, endPoint, _detector);
        voice.Mixer.Boost = SpeakerBoost;
        voice.ReadyChanged += ready => EventBus.Instance.PublishOnUIThreadAsync(new VOIPStatusMessage(ready));
        _voice = voice;

        try
        {
            StartSpeakers();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting audio Output - Quitting! " + ex.Message);
            ShowOutputError("Problem Initialising Audio Output!");
            Environment.Exit(1);
        }

        try
        {
            StartMicPassthrough();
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
                StartMicrophone();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error starting audio Input - Quitting! " + ex.Message);
                ShowInputError("Problem initialising Audio Input!");
                Environment.Exit(1);
            }

        voice.Start();
        InputDeviceManager.Instance.StartPTTListening(pressed => voice.PushToTalk.Update(pressed
            .Where(binding => binding.IsActive).Select(binding => binding.MainDevice.InputBind)));

        EventBus.Instance.SubscribeOnBackgroundThread(this);
    }

    private void StartSpeakers()
    {
        var speakers = (MMDevice)_audioOutputSingleton.SelectedAudioOutput.Value ??
                       SRSWasapiOut.GetDefaultAudioEndpoint();
        _waveOut = new SRSWasapiOut(speakers, AudioClientShareMode.Shared, true, 40, _windowsN);

        var output = _voice.Mixer.Output;
        _waveOut.Init(speakers.AudioClient.MixFormat.Channels == 1 ? output.ToMono() : output.ToStereo());
        _waveOut.Play();
    }

    /// <summary>Plays the player's own transmissions on a device of their choice.</summary>
    private void StartMicPassthrough()
    {
        if (_audioOutputSingleton.SelectedMicAudioOutput.Value is not MMDevice device) return;

        _micWaveOut = new SRSWasapiOut(device, AudioClientShareMode.Shared, true, 40, _windowsN);
        var buffer = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 1))
        {
            ReadFully = true,
            DiscardOnBufferOverflow = true
        };

        var output = buffer.ToSampleProvider();
        _micWaveOut.Init(device.AudioClient.MixFormat.Channels == 1 ? output : output.ToStereo());
        _micWaveOut.Play();

        _micWaveOutBuffer = buffer;
        _voice.Microphone.Sent += PlayOwnVoice;
    }

    private void PlayOwnVoice(float[] samples)
    {
        var bytes = MemoryMarshal.AsBytes(samples.AsSpan());
        if (_micOutputBytes.Length < bytes.Length) _micOutputBytes = new byte[bytes.Length];
        bytes.CopyTo(_micOutputBytes);
        _micWaveOutBuffer.AddSamples(_micOutputBytes, 0, bytes.Length);
    }

    private void StartMicrophone()
    {
        var device = (MMDevice)_audioInputSingleton.SelectedAudioInput.Value ?? WasapiCapture.GetDefaultCaptureDevice();

        if (!WineDetector.IsRunningUnderWine())
            try
            {
                device.AudioEndpointVolume.Mute = false;
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Failed to forcibly unmute: " + ex.Message);
            }

        _wasapiCapture = new WasapiCapture(device, true);
        _wasapiCapture.ShareMode = AudioClientShareMode.Shared;
        _wasapiCapture.DataAvailable += WasapiCaptureOnDataAvailable;
        _wasapiCapture.RecordingStopped += WasapiCaptureOnRecordingStopped;

        _wasapiCapture.StartRecording();
    }

    private void WasapiCaptureOnRecordingStopped(object sender, StoppedEventArgs e)
    {
        Logger.Error("Recording Stopped");
    }

    private void WasapiCaptureOnDataAvailable(object sender, WaveInEventArgs e)
    {
        //create and use in the same thread or COM issues
        _resampler ??= new EventDrivenResampler(_windowsN, _wasapiCapture.WaveFormat,
            new WaveFormat(Constants.MIC_SAMPLE_RATE, 16, 1));

        if (e.BytesRecorded > 0) _voice.Microphone.Add(_resampler.Resample(e.Buffer, e.BytesRecorded));
    }

    private void ShowInputError(string message)
    {
        var audioInputErrorDialog = TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = "Audio Input Error",
            Heading = message,
            Text =
                $"If you are using Windows 10 or above, this could be caused by your privacy settings (make sure to allow apps to access your microphone)." +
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
                    Text = "JOIN DISCORD SERVER",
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
                    Text = "JOIN DISCORD SERVER",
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

    public void StopEncoding()
    {
        lock (_lock)
        {
            InputDeviceManager.Instance.StopListening();
            _voice?.Stop();

            _wasapiCapture?.StopRecording();
            _wasapiCapture?.Dispose();
            _wasapiCapture = null;

            _resampler?.Dispose(true);
            _resampler = null;

            _waveOut?.Stop();
            _waveOut?.Dispose();
            _waveOut = null;

            _micWaveOut?.Stop();
            _micWaveOut?.Dispose();
            _micWaveOut = null;

            _voice?.Dispose();
            _voice = null;

            _detector?.Dispose();
            _detector = null;

            EventBus.Instance.Unsubscribe(this);
        }
    }
}