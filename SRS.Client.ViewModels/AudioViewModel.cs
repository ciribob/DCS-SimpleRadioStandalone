using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>Devices, volume, level meters and the preview of the own microphone.</summary>
public sealed partial class AudioViewModel : ObservableObject
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IClientAudio _audio;
    private readonly IClientDialogs _dialogs;
    private readonly ISettingsStore<ClientSettings> _settings;

    private SoundDevice _microphone;
    private SoundDevice _ownVoiceOutput;
    private SoundDevice _speaker;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanPreview), nameof(CanChangeDevices))]
    private bool _isConnected;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanChangeDevices))]
    private bool _isPreviewing;

    [ObservableProperty] private float _microphoneLevel = -100;
    [ObservableProperty] private float _speakerLevel = -100;

    public AudioViewModel(IClientAudio audio, ISettingsStore<ClientSettings> settings, IClientDialogs dialogs)
    {
        _audio = audio;
        _settings = settings;
        _dialogs = dialogs;
        audio.SpeakerBoost = Scale;

        var saved = settings.Current;
        Microphones = audio.Microphones;
        Speakers = audio.Speakers;
        OwnVoiceOutputs = audio.OwnVoiceOutputs;
        _microphone = Saved("microphone", Microphones, saved.AudioInputDeviceId);
        _speaker = Saved("speakers", Speakers, saved.AudioOutputDeviceId);
        _ownVoiceOutput = Saved("mic output", OwnVoiceOutputs, saved.MicOutputDeviceId);
    }

    public IReadOnlyList<SoundDevice> Microphones { get; }
    public IReadOnlyList<SoundDevice> Speakers { get; }
    public IReadOnlyList<SoundDevice> OwnVoiceOutputs { get; }

    /// <summary>Null when there is none.</summary>
    public SoundDevice Microphone
    {
        get => _microphone;
        set
        {
            if (value != null && SetProperty(ref _microphone, value))
                _settings.Update(s => s with { AudioInputDeviceId = value.Id ?? "default" });
        }
    }

    public SoundDevice Speaker
    {
        get => _speaker;
        set
        {
            if (value != null && SetProperty(ref _speaker, value))
                _settings.Update(s => s with { AudioOutputDeviceId = value.Id ?? "default" });
        }
    }

    /// <summary>Where the own voice goes, usually for recording.</summary>
    public SoundDevice OwnVoiceOutput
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

    public string SpeakerBoostText => VolumeConversionHelper.ConvertLinearDiffToDB(Scale);
    private float Scale => VolumeConversionHelper.ConvertVolumeSliderToScale((float)SpeakerBoost);
    private ChosenDevices Chosen => new(Microphone?.Id, Speaker?.Id, OwnVoiceOutput?.Id);

    /// <summary>A device that isn't there now keeps its place in the settings, for when it is back.</summary>
    private static SoundDevice Saved(string what, IReadOnlyList<SoundDevice> devices, string id)
    {
        id = id.Trim();
        var used = devices.FirstOrDefault(device => device.Id != null && device.Id.Trim() == id) ??
                   devices.FirstOrDefault();
        Logger.Info($"Saved {what}: '{id}', using {used?.Name ?? "none"}");
        return used;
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

        _audio.StartPreview(Chosen);
        IsPreviewing = _audio.IsPreviewing;
    }
}