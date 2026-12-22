using System;
using System.Media;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

/// <summary>Connects a <see cref="VoiceClient" /> to the audio devices and buttons the player has chosen.</summary>
public sealed class WindowsAudio : IClientAudio
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly AudioInputSingleton _audioInputSingleton = AudioInputSingleton.Instance;
    private readonly AudioOutputSingleton _audioOutputSingleton = AudioOutputSingleton.Instance;
    private readonly WindowsInput _input;
    private readonly object _lock = new();

    private VoiceDevices _devices;
    private AudioPreview _preview;
    private float _speakerBoost = 1.0f;
    private VoiceClient _voice;

    public WindowsAudio(WindowsInput input)
    {
        _input = input;
    }

    public bool IsMicrophoneAvailable => _audioInputSingleton.MicrophoneAvailable;
    public bool IsPreviewing => _preview is { IsPreviewing: true };
    public float MicrophoneLevel => _preview?.MicMax ?? _voice?.Microphone.Level ?? -100;
    public float SpeakerLevel => _preview?.SpeakerMax ?? _voice?.Mixer.Level ?? -100;

    public float SpeakerBoost
    {
        set
        {
            _speakerBoost = value;
            if (_voice is { } voice) voice.Mixer.Boost = value;
            if (_preview is { } preview) preview.SpeakerBoost = value;
        }
    }

    public void Start(VoiceClient voice)
    {
        voice.Mixer.Boost = _speakerBoost;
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

        _input.Start(voice);
    }

    public void StartPreview()
    {
        try
        {
            _preview = new AudioPreview { SpeakerBoost = _speakerBoost };
            _preview.StartPreview();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Unable to preview audio - likely output device error - Pick another");
        }
    }

    public void StopPreview()
    {
        _preview?.StopEncoding();
        _preview = null;
    }

    public void PlayConnected()
    {
        Play(Sounds.BeepConnected);
    }

    public void PlayDisconnected()
    {
        Play(Sounds.BeepDisconnected);
    }

    public void Stop()
    {
        lock (_lock)
        {
            _input.Stop();
            _voice?.Stop();

            _devices?.Dispose();
            _devices = null;

            _voice = null;
        }
    }

    private static void Play(SoundPlayer sound)
    {
        try
        {
            sound.Play();
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Failed to play the connection sound");
        }
    }
}