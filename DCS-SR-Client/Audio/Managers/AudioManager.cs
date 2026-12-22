using System;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

/// <summary>Connects a <see cref="VoiceClient" /> to the audio devices and buttons the player has chosen.</summary>
public class AudioManager
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly AudioInputSingleton _audioInputSingleton = AudioInputSingleton.Instance;
    private readonly AudioOutputSingleton _audioOutputSingleton = AudioOutputSingleton.Instance;
    private readonly object _lock = new();

    private VoiceDevices _devices;
    private float _speakerBoost = 1.0f;
    private VoiceClient _voice;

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

    public void StartEncoding(VoiceClient voice)
    {
        voice.Mixer.Boost = SpeakerBoost;
        voice.ReadyChanged += ready => EventBus.Instance.PublishOnUIThreadAsync(new VOIPStatusMessage(ready));
        _voice = voice;

        var devices = new VoiceDevices(voice, AudioDevices.Backend);
        _devices = devices;

        try
        {
            devices.StartSpeakers(_audioOutputSingleton.SelectedAudioOutput.Id);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting audio Output - Quitting! " + ex.Message);
            AudioErrorDialogs.ShowOutput("Problem Initialising Audio Output!");
            Environment.Exit(1);
        }

        try
        {
            // unlike the others, without a choice it is off
            if (_audioOutputSingleton.SelectedMicAudioOutput.Id is { } ownVoice) devices.StartOwnVoice(ownVoice);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting mic audio Output - Quitting! " + ex.Message);
            AudioErrorDialogs.ShowOutput("Problem Initialising Mic Audio Output!");
            Environment.Exit(1);
        }

        if (_audioInputSingleton.MicrophoneAvailable)
            try
            {
                devices.StartMicrophone(_audioInputSingleton.SelectedAudioInput.Id);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error starting audio Input - Quitting! " + ex.Message);
                AudioErrorDialogs.ShowInput();
                Environment.Exit(1);
            }

        InputDeviceManager.Instance.StartPTTListening(pressed => voice.PushToTalk.Update(pressed
            .Where(binding => binding.IsActive).Select(binding => binding.MainDevice.InputBind)));
    }

    public void StopEncoding()
    {
        lock (_lock)
        {
            InputDeviceManager.Instance.StopListening();
            _voice?.Stop();

            _devices?.Dispose();
            _devices = null;

            _voice = null;
        }
    }
}