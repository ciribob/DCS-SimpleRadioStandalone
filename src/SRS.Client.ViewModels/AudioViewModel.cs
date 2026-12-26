using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NLog;
using SRS.Audio;
using SRS.Client.Core.Voice;
using SRS.Settings;

namespace SRS.Client.ViewModels;

/// <summary>Devices, volume, level meters and the preview of the own microphone.</summary>
public sealed partial class AudioViewModel : ObservableObject
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IClientAudio _audio;
    private readonly IClientDialogs _dialogs;
    private readonly ISettingsStore<ClientSettings> _settings;

    private SoundDevice? _microphone;
    private SoundDevice? _ownVoiceOutput;
    private SoundDevice? _speaker;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanPreview), nameof(CanChangeDevices))]
    private bool _isConnected;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanChangeDevices))]
    private bool _isPreviewing;

    [ObservableProperty] private float _microphoneLevel = -100;
    [ObservableProperty] private float _speakerLevel = -100;

    public AudioViewModel(IClientAudio audio, ISettingsStore<ClientSettings> settings, IClientDialogs dialogs, ClientWords words)
    {
        Words = words;
        _audio = audio;
        _settings = settings;
        _dialogs = dialogs;
        audio.SpeakerBoost = Scale;

        var saved = settings.Current;
        (Microphones, _microphone) = WithSaved("microphone", audio.Microphones, saved.AudioInputDeviceId);
        (Speakers, _speaker) = WithSaved("speakers", audio.Speakers, saved.AudioOutputDeviceId);
        (OwnVoiceOutputs, _ownVoiceOutput) = WithSaved("mic output", audio.OwnVoiceOutputs, saved.MicOutputDeviceId);
    }

    internal ClientWords Words { get; }
    public IReadOnlyList<SoundDevice> Microphones { get; }
    public IReadOnlyList<SoundDevice> Speakers { get; }
    public IReadOnlyList<SoundDevice> OwnVoiceOutputs { get; }

    /// <summary>Null when there is none.</summary>
    public SoundDevice? Microphone
    {
        get => _microphone;
        set
        {
            if (value != null && SetProperty(ref _microphone, value))
                _settings.Update(s => s with { AudioInputDeviceId = value.Id ?? "default" });
        }
    }

    public SoundDevice? Speaker
    {
        get => _speaker;
        set
        {
            if (value != null && SetProperty(ref _speaker, value))
                _settings.Update(s => s with { AudioOutputDeviceId = value.Id ?? "default" });
        }
    }

    /// <summary>Where the own voice goes, usually for recording.</summary>
    public SoundDevice? OwnVoiceOutput
    {
        get => _ownVoiceOutput;
        set
        {
            if (value != null && SetProperty(ref _ownVoiceOutput, value))
                _settings.Update(s => s with { MicOutputDeviceId = value.Id ?? "" });
        }
    }

    public bool IsMicrophoneAvailable => Microphones.Count > 0;
    public bool CanPreview => IsMicrophoneAvailable && !IsConnected;
    public bool CanChangeDevices => !IsPreviewing && !IsConnected;

    /// <summary>The position of a slider, from 0 to 1.</summary>
    public double SpeakerBoost
    {
        get => _settings.Current.SpeakerBoost;
        set
        {
            _settings.Update(s => s with { SpeakerBoost = value });
            _audio.SpeakerBoost = Scale;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SpeakerBoostText));
        }
    }

    public string SpeakerBoostText => Decibels.ConvertLinearDiffToDB(Scale);
    private float Scale => Decibels.ConvertVolumeSliderToScale((float)SpeakerBoost);
    private ChosenDevices Chosen => new(Available(Microphone, _audio.Microphones), Available(Speaker, _audio.Speakers),
        Available(OwnVoiceOutput, _audio.OwnVoiceOutputs));

    /// <summary>
    ///     A device that isn't there now keeps its place in the settings, for when it is back. Until then it is in the list
    ///     as what is used instead, so that the user can still choose the default for good.
    /// </summary>
    private (IReadOnlyList<SoundDevice>, SoundDevice?) WithSaved(string what, IReadOnlyList<SoundDevice> devices,
        string id)
    {
        id = id.Trim();
        var used = devices.FirstOrDefault(device => device.Id != null && device.Id.Trim() == id) ??
                   devices.FirstOrDefault();
        Logger.Info($"Saved {what}: '{id}', using {used?.Name ?? "none"}");
        if (used is not { Id: null } || id is "" or "default") return (devices, used);

        var missing = new SoundDevice(id, string.Format(Words.SavedDeviceMissing, used.Name));
        return ([.. devices, missing], missing);
    }

    private static string? Available(SoundDevice? chosen, IReadOnlyList<SoundDevice> devices)
    {
        return devices.Any(device => device.Id == chosen?.Id) ? chosen?.Id : null;
    }

    public void Refresh()
    {
        MicrophoneLevel = _audio.MicrophoneLevel;
        SpeakerLevel = _audio.SpeakerLevel;
    }

    public void StopPreview()
    {
        _audio.StopPreview();
        IsPreviewing = false;
    }

    internal void Start(VoiceClient voice)
    {
        _audio.Start(voice, Chosen);
    }

    internal void Stop()
    {
        _audio.Stop();
    }

    internal void PlayConnectionSound(bool connected)
    {
        if (!_settings.Current.PlayConnectionSounds) return;

        if (connected) _audio.PlayConnected();
        else _audio.PlayDisconnected();
    }

    internal async Task WarnAboutSameDeviceAsync()
    {
        if (OwnVoiceOutput?.Id is { } id && id == Speaker?.Id)
            await _dialogs.ShowSameDeviceWarningAsync();
    }

    [RelayCommand]
    private async Task PreviewAsync()
    {
        if (IsPreviewing)
        {
            StopPreview();
            return;
        }

        if (!CanPreview)
        {
            Logger.Info("Unable to preview audio, no valid audio input device available or selected");
            return;
        }

        await WarnAboutSameDeviceAsync();
        if (IsConnected) return;

        try
        {
            _audio.StartPreview(Chosen);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error starting the audio preview");
            StopPreview();
            await _dialogs.ShowAudioProblemAsync(SoundProblem.From(ex, false, Words));
        }

        IsPreviewing = _audio.IsPreviewing;
    }
}