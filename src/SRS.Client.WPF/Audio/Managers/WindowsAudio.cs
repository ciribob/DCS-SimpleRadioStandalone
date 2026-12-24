using System;
using System.Collections.Generic;
using System.Linq;
using System.Media;
using NLog;
using SRS.Audio.Devices;
using SRS.Client.Core.Voice;
using SRS.Client.ViewModels;
using SRS.Client.WPF.Properties;
using SRS.Settings;
using SRS.Client.WPF.UI;

namespace SRS.Client.WPF.Audio.Managers;

/// <summary>Connects a <see cref="VoiceClient" /> to the audio devices and buttons the player has chosen.</summary>
public sealed class WindowsAudio : IClientAudio
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly WindowsInput _input;
    private readonly ClientSettingsStore _settings;
    private readonly object _lock = new();

    private VoiceDevices _devices;
    private VoicePreview _preview;
    private float _speakerBoost = 1.0f;
    private VoiceClient _voice;

    public WindowsAudio(WindowsInput input, ClientSettingsStore settings)
    {
        _settings = settings;
        _input = input;

        var microphones = AudioDevices.Backend.Inputs();
        Microphones = microphones.Count == 0 ? [] : Choices(Resources.DefaultMicrophone, microphones);
        var speakers = AudioDevices.Backend.Outputs();
        Speakers = Choices(Resources.DefaultSpeakers, speakers);
        OwnVoiceOutputs = Choices(Resources.DefaultNoPassthru, speakers);
    }

    public IReadOnlyList<SoundDevice> Microphones { get; }
    public IReadOnlyList<SoundDevice> Speakers { get; }
    public IReadOnlyList<SoundDevice> OwnVoiceOutputs { get; }
    public bool IsPreviewing => _preview != null;
    public float MicrophoneLevel => _preview?.MicrophoneLevel ?? _voice?.Microphone.Level ?? -100;
    public float SpeakerLevel => _preview?.SpeakerLevel ?? _voice?.Mixer.Level ?? -100;

    public float SpeakerBoost
    {
        set
        {
            _speakerBoost = value;
            if (_voice is { } voice) voice.Mixer.Boost = value;
            if (_preview is { } preview) preview.SpeakerBoost = value;
        }
    }

    public void Start(VoiceClient voice, ChosenDevices chosen)
    {
        voice.Mixer.Boost = _speakerBoost;
        _voice = voice;

        var devices = new VoiceDevices(voice, AudioDevices.Backend);
        _devices = devices;

        try
        {
            devices.StartSpeakers(chosen.Speakers);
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
            if (chosen.OwnVoice is { } ownVoice) devices.StartOwnVoice(ownVoice);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting mic audio Output - Quitting! " + ex.Message);
            AudioErrorDialogs.ShowOutput("Problem Initialising Mic Audio Output!");
            Environment.Exit(1);
        }

        if (Microphones.Count > 0)
            try
            {
                devices.StartMicrophone(chosen.Microphone);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error starting audio Input - Quitting! " + ex.Message);
                AudioErrorDialogs.ShowInput();
                Environment.Exit(1);
            }

        _input.Start(voice);
    }

    public void StartPreview(ChosenDevices chosen)
    {
        _preview = new VoicePreview(_settings, AudioDevices.Backend) { SpeakerBoost = _speakerBoost };
        try
        {
            _preview.StartSpeakers(chosen.Speakers);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting audio Output - Quitting! " + ex.Message);
            AudioErrorDialogs.ShowOutput("Problem Initialising Audio Output!");
            Environment.Exit(1);
        }

        try
        {
            _preview.StartMicrophone(chosen.Microphone);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting audio Input - Quitting! " + ex.Message);
            AudioErrorDialogs.ShowInput();
            Environment.Exit(1);
        }
    }

    public void StopPreview()
    {
        _preview?.Dispose();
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

    private static List<SoundDevice> Choices(string none, IEnumerable<AudioDevice> devices)
    {
        return [new SoundDevice(null, none), .. devices.Select(device => new SoundDevice(device.Id, device.Name))];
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