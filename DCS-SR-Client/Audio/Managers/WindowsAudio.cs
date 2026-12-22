using System;
using System.Collections.Generic;
using System.Linq;
using System.Media;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Properties;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;

/// <summary>Connects a <see cref="VoiceClient" /> to the audio devices and buttons the player has chosen.</summary>
public sealed class WindowsAudio : IClientAudio
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly WindowsInput _input;
    private readonly object _lock = new();

    private VoiceDevices _devices;
    private AudioPreview _preview;
    private float _speakerBoost = 1.0f;
    private VoiceClient _voice;

    public WindowsAudio(WindowsInput input)
    {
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
        try
        {
            _preview = new AudioPreview { SpeakerBoost = _speakerBoost };
            _preview.StartPreview(chosen);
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