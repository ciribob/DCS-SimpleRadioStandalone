using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>Volume, level meters and the preview of the own microphone.</summary>
public sealed partial class AudioViewModel : ObservableObject
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IClientAudio _audio;
    private readonly IClientDialogs _dialogs;
    private readonly ISettingsStore<ClientSettings> _settings;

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
    }

    public bool IsMicrophoneAvailable => _audio.IsMicrophoneAvailable;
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
        _audio.Start(voice);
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
        if (_settings.Current.MicOutputDeviceId == _settings.Current.AudioOutputDeviceId)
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

        _audio.StartPreview();
        IsPreviewing = _audio.IsPreviewing;
    }
}