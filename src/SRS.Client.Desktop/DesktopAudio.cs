using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NAudio.Wave;
using NLog;
using SRS.Audio.Devices;
using SRS.Client.Core.Voice;
using SRS.Client.ViewModels;
using SRS.Settings;
using SRS.Texts;

namespace SRS.Client.Desktop;

/// <summary>Connects the voice of a connection to the sound devices and keys the player has chosen.</summary>
public sealed class DesktopAudio : IClientAudio
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IAudioBackend _backend;
    private readonly DesktopKeys _keys;
    private readonly ClientSettingsStore _settings;

    private float _boost = 1;
    private VoiceDevices? _devices;
    private VoicePreview? _preview;
    private VoiceClient? _voice;

    public DesktopAudio(IAudioBackend backend, DesktopKeys keys, ClientSettingsStore settings)
    {
        _backend = backend;
        _keys = keys;
        _settings = settings;

        var microphones = backend.Inputs();
        Microphones = microphones.Count == 0 ? [] : Choices(ClientTexts.DefaultMicrophone, microphones);
        var speakers = backend.Outputs();
        Speakers = Choices(ClientTexts.DefaultSpeakers, speakers);
        OwnVoiceOutputs = Choices(ClientTexts.DefaultNoPassthru, speakers);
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
            _boost = value;
            if (_voice is { } voice) voice.Mixer.Boost = value;
            if (_preview is { } preview) preview.SpeakerBoost = value;
        }
    }

    /// <summary>After an error here the view model ends the connection and tells the user.</summary>
    public void Start(VoiceClient voice, ChosenDevices devices)
    {
        voice.Mixer.Boost = _boost;
        _voice = voice;
        _devices = new VoiceDevices(voice, _backend);
        Open(SoundDeviceKind.Speakers, devices.Speakers, Speakers, _devices.StartSpeakers);

        // unlike the others, without a choice it is off
        if (devices.OwnVoice != null)
            Open(SoundDeviceKind.OwnVoiceOutput, devices.OwnVoice, OwnVoiceOutputs, _devices.StartOwnVoice);
        if (Microphones.Count > 0)
            Open(SoundDeviceKind.Microphone, devices.Microphone, Microphones, _devices.StartMicrophone);
        _keys.Start(voice);
    }

    public void Stop()
    {
        _keys.Stop();
        _voice?.Stop();
        _devices?.Dispose();
        _devices = null;
        _voice = null;
    }

    public void StartPreview(ChosenDevices devices)
    {
        _preview = new VoicePreview(_settings, _backend) { SpeakerBoost = _boost };
        Open(SoundDeviceKind.Speakers, devices.Speakers, Speakers, _preview.StartSpeakers);
        Open(SoundDeviceKind.Microphone, devices.Microphone, Microphones, _preview.StartMicrophone);
    }

    public void StopPreview()
    {
        _preview?.Dispose();
        _preview = null;
    }

    public void PlayConnected()
    {
        Play("beep-connected.wav"); // from https://freesound.org/people/pan14/sounds/263124/ @ 2018-10-03
    }

    public void PlayDisconnected()
    {
        Play("beep-disconnected.wav"); // from https://freesound.org/people/pan14/sounds/263123/ @ 2018-10-03
    }

    private static void Open(SoundDeviceKind kind, string? id, IReadOnlyList<SoundDevice> devices, Action<string?> open)
    {
        try
        {
            open(id);
        }
        catch (Exception ex)
        {
            throw new SoundDeviceException(kind, devices.FirstOrDefault(device => device.Id == id)?.Name ?? id ?? "", ex);
        }
    }

    private static List<SoundDevice> Choices(string none, IEnumerable<AudioDevice> devices)
    {
        return [new SoundDevice(null, none), .. devices.Select(device => new SoundDevice(device.Id, device.Name))];
    }

    /// <summary>On the default device.</summary>
    private void Play(string name)
    {
        const uint async = 0x1, noDefault = 0x2, isFile = 0x20000;
        var file = Path.Combine(AppContext.BaseDirectory, "AudioEffects", name);
        if (!OperatingSystem.IsWindows())
        {
            _ = PlayAsync(file);
            return;
        }

        if (!PlaySound(file, 0, async | noDefault | isFile))
            Logger.Warn($"Failed to play {name}");
    }

    private async Task PlayAsync(string file)
    {
        try
        {
            await using var sound = new WaveFileReader(file);
            using var speakers = _backend.OpenOutput(null, sound.ToSampleProvider(), TimeSpan.FromMilliseconds(80));
            speakers.Start();
            await Task.Delay(sound.TotalTime + TimeSpan.FromMilliseconds(200)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, $"Failed to play {file}");
        }
    }

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", CharSet = CharSet.Unicode)]
    private static extern bool PlaySound(string file, nint module, uint flags);
}
